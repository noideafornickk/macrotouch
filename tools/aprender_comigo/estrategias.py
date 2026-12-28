"""Leitura visual depois da primeira defesa. Não há acesso a cliques nesta etapa."""
from formacao import mesma_formacao, terreno_livre
from inicio import LACUNA, continua, painel_star, terminou, viu, vitoria_continua

SALDO_INDICIO = 40_000
CUSTO_BRONZE = 2519
CUSTO_SOUL = 3500
ESPERA_MINIMA = 800
JANELA_LISTA = 5000
UNIDADES = {
    "bronze": "Bronze Infectia", "soul": "Soulshard Stem", "star": "Star Fruit",
    "witch": "Witchleaf", "trans": "Transfiguration Flower",
    "grim": "Grim Gardener", "clover": "Holographic Clover",
}
REFORCOS = ("witch", "trans", "grim", "clover")


def par_estavel(defesa):
    """A confirmação visual pode ocorrer só depois de outras unidades."""
    eventos = defesa["eventos"]
    anterior, atual = eventos.get("anterior_fileira"), eventos.get("fileira")
    if not anterior or not atual or not eventos.get("star"):
        return False
    return (eventos["star"]["t"] < anterior["t"] and continua(anterior, atual)
            and not anterior.get("repetida") and not atual.get("repetida")
            and mesma_formacao(anterior.get("centros"), atual.get("centros"))
            and (not defesa["bloqueio"] or atual["t"] < defesa["bloqueio"]["t"]))


def formacao_estavel(defesa):
    """Só a formação inicial permite associar os plantios da entrada."""
    return par_estavel(defesa) and all(
        u == "star" or q["t"] > defesa["eventos"]["fileira"]["t"]
        for u, q in defesa["unidades"].items())


def _linhas_maximas(q):
    """O índice vem da barra, não da ordem de chegada dos retratos."""
    lista = q.get("lista")
    if (not lista or lista.get("total") != 5 or q.get("gerente") is not True
            or q.get("cinco_entrada") is not True or q.get("auto_geral") is not True
            or not q.get("centros") or q.get("unidade") or viu(q, "selecao") or viu(q, "plantio")
            or not 1 <= len(lista["linhas"]) <= 2):
        return ()
    indices = []
    for linha in lista["linhas"]:
        i = linha.get("indice")
        if (type(i) is not int or not 1 <= i <= 5 or linha.get("estrela") is not True
                or linha.get("nivel") != 5 or (indices and i != indices[-1] + 1)):
            return ()
        indices.append(i)
    return tuple(indices)


def conferir_lista(fotos):
    """Conserva uma única leitura contínua, mesmo ao voltar a uma linha já vista.

    Cada posição aponta para a última foto que a comprova. Só o saldo visível
    no instante da decisão pode sustentar a proposta de passar aos reforços.
    """
    vistas, melhor = {}, {}
    anterior = base = None
    for q in fotos:
        t = q["t"]
        if (q.get("quebra") or not q["notas"] or terminou(q) or viu(q, "nivel") or viu(q, "plantio")
                or q.get("unidade") in ("bronze", "soul", *REFORCOS)
                or anterior is not None and not 0 < t - anterior <= LACUNA):
            break
        anterior = t
        indices = _linhas_maximas(q)
        if not indices:
            vistas.clear()
            base = None
            continue
        if base is None or not mesma_formacao(base, q["centros"]):
            vistas.clear()
            base = q["centros"]
        vistas = {i: foto for i, foto in vistas.items() if t - foto["t"] <= JANELA_LISTA}
        if q.get("repetida"):
            continue
        vistas.update(dict.fromkeys(indices, q))
        if len(vistas) > len(melhor):
            melhor = vistas.copy()
        if len(vistas) == 5 and type(q.get("saldo")) is int and q["saldo"] >= CUSTO_BRONZE + CUSTO_SOUL:
            return vistas, q
    return melhor, None


def oportunidade(fotos, valor=SALDO_INDICIO):
    """Uma hipótese para revisão. Mesmo um saldo alto não prova o nível de cinco unidades."""
    anterior = inicio = None
    for q in fotos:
        saldo = q.get("saldo")
        if (q.get("quebra") or terminou(q) or viu(q, "nivel") or viu(q, "plantio")
                or q.get("unidade") in ("bronze", "soul", *REFORCOS)):
            break
        if (not q["notas"] or q.get("repetida") or viu(q, "selecao")
                or q.get("gerente") is not True or q.get("auto_geral") is not True
                or q.get("duas_max") is not True or q.get("cinco_entrada") is not True
                or q.get("niveisVisiveis") != [5, 5] or type(saldo) is not int
                or saldo < max(valor, CUSTO_BRONZE + CUSTO_SOUL)):
            anterior = inicio = None
            continue
        if (anterior is None or not continua(anterior, q)
                or (inicio.get("centros") and not mesma_formacao(inicio["centros"], q.get("centros")))
                or q["saldo"] < anterior["saldo"]):
            inicio = q
        elif q["t"] - inicio["t"] >= ESPERA_MINIMA:
            return inicio, q
        anterior = q
    return None


def observar_defesa(fotos):
    """Segue uma rodada até o primeiro resultado. Depois de um bloqueio,
    mantém as evidências para auditoria, sem destravar o caminho original.
    """
    ev = {}
    unidades, alvos, lotes = {}, [], []
    estrategia = None
    comecou = em_jogo = alvo_visivel = votacao_fechada = False
    auto_desligado = None
    anterior = None
    bloqueio = None
    amostras, niveis, linhas = [], {}, {}
    ultimo_saldo = None
    fim = None
    indice_titulo = None
    for i, q in enumerate(fotos):
        # O relógio do macro exclui o tempo sem foco. Não há como saber
        # quantos eventos ocorreram nesse intervalo, nem se a rodada mudou.
        if q.get("quebra"):
            bloqueio = bloqueio or q
            break
        if not comecou and viu(q, "nivel") and not terminou(q):
            comecou = True
            ev["voto"] = q
        if not comecou:
            continue
        if not q["notas"] or anterior is not None and not 0 < q["t"] - anterior <= LACUNA:
            bloqueio = bloqueio or q
            auto_desligado = ultimo_saldo = None
        anterior = q["t"]
        fim = q["t"]
        if terminou(q):
            if viu(q, "resultado") and indice_titulo is None:
                indice_titulo = i
                ev["resultado"] = q
            if viu(q, "derrota"):
                ev.setdefault("derrota", q)
            if viu(q, "vitoria") or viu(q, "derrota"):
                ev["botao"] = q
                if indice_titulo is not None and vitoria_continua(fotos[indice_titulo:i + 1]):
                    ev["vitoria_confirmada"] = q
                break
            continue
        if "resultado" in ev:
            if viu(q, "nivel"):
                break
            continue
        if (votacao_fechada or em_jogo) and viu(q, "nivel"):
            bloqueio = bloqueio or q
            break
        if viu(q, "chegada") or viu(q, "ligado"):
            votacao_fechada = True
        if painel_star(q):
            ev.setdefault("star", q)
            em_jogo = True
        if not em_jogo:
            continue
        amostras.append(q)
        u = q.get("unidade")
        if u:
            unidades.setdefault(u, q)
        # Uma foto parcial ajuda a revisar o começo, mas nunca comprova cinco.
        if (len(unidades) == 1 and not bloqueio and "fileira" not in ev
                and not q.get("repetida") and terreno_livre(q)
                and len(ev.get("parcial", {}).get("centros", ())) < len(q.get("centros") or ()) < 5):
            ev["parcial"] = q
        if q.get("cinco_entrada") is True and "fileira" not in ev:
            ev["fileira"] = q
            if q.get("base_formacao") is not None:
                ev["anterior_fileira"] = fotos[q["base_formacao"]]
        # Uma abertura com o botão já verde mostra o estado inicial. Só
        # contar uma ativação se o quadro anterior desta abertura era cinza.
        auto = q.get("auto_geral") if q["notas"] and q.get("gerente") is True else None
        if auto is True:
            if auto_desligado is not None or "geral" not in ev:
                lotes.append((auto_desligado, q))
            ev.setdefault("geral", q)
            if q.get("duas_max") is True and "bronze" not in unidades and "soul" not in unidades:
                ev.setdefault("duas", q)
                saldo = q.get("saldo")
                if saldo is not None and ultimo_saldo is not None and saldo < ultimo_saldo:
                    ev.setdefault("queda", q)
                ultimo_saldo = saldo
        else:
            ultimo_saldo = None
        auto_desligado = q if auto is False else None
        if u == "bronze":
            if q.get("auto_bronze") is True:
                ev.setdefault("individual", q)
            elif q.get("auto_bronze") is False and "individual" in ev and "maximo" not in ev:
                ev.setdefault("interrompeu_auto", q)
            nivel = q.get("nivel_bronze")
            if nivel is not None and nivel == q.get("nivel"):
                niveis.setdefault(nivel, q)
            if q.get("bronze_max") is True and nivel == q.get("nivel") == 5:
                ev.setdefault("maximo", q)
            elif q.get("bronze_max") is False:
                ev.setdefault("evoluindo", q)
        # O primeiro caminho observado permanece o mesmo até o resultado.
        if estrategia is None:
            if u == "bronze" and "reforcos" not in ev:
                estrategia = "bronze"
                ev["ramo"] = q
            elif ("geral" in ev and ("fileira" in ev or "duas" in ev)
                  and "soul" not in unidades and "reforcos" not in ev and u not in REFORCOS):
                estrategia = "star"
                ev["ramo"] = q
        if u in REFORCOS:
            ev.setdefault("reforcos", q)
        if viu(q, "alvo") and u in ("witch", "trans"):
            if not alvo_visivel:
                alvos.append(q)
            alvo_visivel = True
        elif q["notas"] and q["notas"].get("alvo", 0) < 75:
            alvo_visivel = False

    limite = ev.get("reforcos", {}).get("t")
    if estrategia == "star":
        # Uma janela tardia no Manager, já depois da Bronze, não pode
        # justificar a espera anterior, mesmo que o saldo volte a subir.
        trecho = []
        inicial = ev.get("fileira", {}).get("centros")
        for q in amostras:
            if q["t"] < ev["ramo"]["t"]:
                continue
            if bloqueio and q["t"] >= bloqueio["t"]:
                break
            if (inicial and q.get("cinco_entrada") is True
                    and not mesma_formacao(inicial, q.get("centros"))):
                break
            trecho.append(q)
        linhas, pronta = conferir_lista(trecho)
        if pronta:
            ev["cinco_max"] = pronta
        elif len(linhas) < 5:
            chance = oportunidade(trecho)
            if chance:
                ev["saldo_inicial"], ev["saldo_confirmado"] = chance
    elif estrategia == "bronze":
        if ("maximo" in ev and limite is not None and ev["maximo"]["t"] < limite
                and (not bloqueio or bloqueio["t"] > limite)):
            ev["antes_reforcos"] = ev["maximo"]
    return dict(estrategia=estrategia, eventos=ev, unidades=unidades, fim=fim,
                alvos=alvos, lotes=lotes, niveis=niveis, linhas=linhas, bloqueio=bloqueio)


def associar_alvos(acoes, alvos, originais, bloqueio=None):
    """Cada sequência de T pode justificar no máximo uma aparição posterior.
    Um estado que já estava visível antes da última tecla não serve de prova.
    """
    grupos = []
    atual = None
    for a in acoes:
        if atual and (a["tecla"] != "T" or a["t"] - atual["fim"] > 1000):
            atual["ate"] = a["t"]
            atual = None
        if a["tecla"] == "T":
            if atual is None:
                atual = dict(fim=a["t"], toques=0, ate=None)
                grupos.append(atual)
            atual["fim"] = a["t"]
            atual["toques"] += 1
    if not originais:
        return grupos, []
    pares = []
    for g in grupos:
        fim = min(g["fim"] + LACUNA, g["ate"] if g["ate"] is not None else float("inf"))
        foto = next((q for q in alvos if q.get("unidade") in ("witch", "trans")
                     and g["fim"] < q["t"] < fim), None)
        if foto and (bloqueio is None or foto["t"] < bloqueio["t"]):
            pares.append(foto["n"])
    return grupos, pares
