"""A primeira oportunidade é escolhida sem consultar os cliques da pessoa."""
from visao import REFERENCIAS

LIMIAR = 85
MARGEM = 10
CUSTO_STAR = 500
LACUNA = 1500
PRAZO_COMPRA = 12000
PRAZO_PAINEL = 2500


def viu(q, sinal):
    return q["notas"].get(sinal, 0) >= LIMIAR


def selecionada(q):
    return viu(q, "selecao") and viu(q, "zero") and not viu(q, "uma")


def disponivel(q):
    """O preço da ficha não indica disponibilidade. Vermelho e verde se parecem."""
    n = q["notas"]
    saldo = q.get("saldo")
    return (selecionada(q) and viu(q, "verde") and "vermelho" in n
            and (saldo is None or saldo >= CUSTO_STAR)
            and n["verde"] - n["vermelho"] >= MARGEM)


def terminou(q):
    return any(viu(q, nome) for nome in ("vitoria", "derrota", "resultado"))


def continua(anterior, q):
    """A captura tem relógio ativo. Uma perda de foco pode durar zero nesse relógio."""
    return not q.get("quebra") and 0 < q["t"] - anterior["t"] <= LACUNA


def vitoria_continua(trecho):
    """Da primeira leitura do título ao primeiro Play Again, ambos inclusive."""
    if len(trecho) < 2 or trecho[0].get("quebra") or not viu(trecho[-1], "vitoria"):
        return False
    for i, q in enumerate(trecho):
        if (not viu(q, "resultado") or viu(q, "derrota") or viu(q, "nivel")
                or (i < len(trecho) - 1 and viu(q, "vitoria"))
                or (i and not continua(trecho[i - 1], q))):
            return False
    return True


def painel_star(q):
    return viu(q, "colocada") and q.get("unidade") == "star"


def ha_painel(q):
    """O botão de fechar continua visível mesmo se o retrato for ilegível."""
    return bool(q.get("painel_aberto") or q.get("unidade") or viu(q, "colocada"))


def painel_conflitante(q, apos_proposta):
    return ha_painel(q) and (not apos_proposta or q.get("unidade") != "star")


def observar(fotos, intervalo=0):
    """Percorre uma única rodada. Nenhum estado de espera reenvia a proposta."""
    eventos = {}
    estado, limite = "voto", None
    anterior = proxima = 0
    for q in fotos:
        t = q["t"]
        if q.get("quebra"):
            return eventos, "A captura foi interrompida durante a abertura."
        if not q["notas"] or t - anterior > LACUNA:
            return eventos, "Uma lacuna interrompeu a leitura da abertura."
        anterior = t
        if t < proxima:
            continue
        proxima = t + intervalo
        if limite is not None and t > limite:
            return eventos, "O prazo terminou. Não repetir a sugestão sem confirmação."
        if terminou(q):
            if estado != "voto":
                return eventos, "O resultado apareceu durante a defesa."
            if viu(q, "derrota") != viu(q, "vitoria"):
                eventos.setdefault("reinicio", q)
            continue
        if estado == "voto":
            if viu(q, "nivel"):
                eventos["voto"] = q
                estado = "preparo"
            continue
        if "ligado" in eventos and viu(q, "nivel"):
            return eventos, "Outra votação iniciou antes da confirmação."
        if painel_star(q):
            eventos["painel"] = q
            if estado == "aguardar":
                return eventos, ""
            return eventos, "O painel apareceu antes de uma oportunidade completa. Ignorar compras posteriores."
        if painel_conflitante(q, estado == "aguardar"):
            return eventos, "O painel não confirma a primeira Star Fruit."
        if estado == "aguardar":
            continue
        if viu(q, "selecao") and viu(q, "uma"):
            return eventos, "Já há uma unidade ou o contador é ambíguo."
        if viu(q, "desligado"):
            if viu(q, "ligado") or estado in ("onda", "compra"):
                return eventos, "A leitura do Auto-skip mudou ou ficou ambígua."
            if estado == "preparo":
                eventos["ativar"] = q
                estado = "ativacao"
            continue
        if estado in ("preparo", "ativacao") and viu(q, "ligado"):
            eventos["ligado"] = q
            estado = "onda"
        if estado == "onda" and viu(q, "chegada"):
            eventos["chegada"] = q
            estado, limite = "compra", t + PRAZO_COMPRA
        if estado == "compra":
            if viu(q, "verde"):
                eventos.setdefault("preco_isolado", q)
            if disponivel(q):
                eventos["compra"] = q
                estado, limite = "aguardar", t + PRAZO_PAINEL
            elif viu(q, "verde"):
                eventos.setdefault("recusada" if viu(q, "selecao") else "sem_selecao", q)
    return eventos, "A gravação terminou sem completar esta sequência."


def conferir_clique(eventos, fotos, acoes, originais):
    """Auditoria posterior com todas as fotos, inclusive as puladas pelo ritmo."""
    if "compra" not in eventos:
        return "pendente", None, "Faltou uma oportunidade completa."
    if "painel" not in eventos:
        return "bloqueado", None, "Uma única sugestão, sem confirmação do painel."
    voto, compra, painel = (eventos[k] for k in ("voto", "compra", "painel"))
    primeiro = next(q for q in fotos if viu(q, "nivel") and not terminou(q))
    trecho = [q for q in fotos if primeiro["t"] < q["t"] <= painel["t"]]
    # Conferir também o intervalo entre o clique e a confirmação. O contador
    # pode passar a um, mas o painel de outra unidade invalida a associação.
    if any(q.get("quebra") or painel_conflitante(q, q["t"] > compra["t"]) for q in trecho):
        return "bloqueado", None, "Houve uma interrupção ou um painel incompatível antes da confirmação."
    if any(not q["notas"] or terminou(q) or
           (q["t"] <= compra["t"] and viu(q, "selecao") and viu(q, "uma")) or
           (q["t"] > eventos["ligado"]["t"] and viu(q, "nivel")) or
           (eventos["ligado"]["t"] <= q["t"] <= compra["t"] and viu(q, "desligado")) for q in trecho):
        return "bloqueado", None, "Uma compra, um resultado ou um contador conflitante ficou fora da amostragem."
    if not originais:
        return "estimado", None, "O preço e o painel apareceram. O horário do clique é estimado."
    inicio = next((q for q in trecho if viu(q, "selecao")), None)
    if not inicio:
        return "pendente", None, "Faltou uma seleção inequívoca."
    # Uma primeira seleção visível com atraso não pode validar um segundo clique.
    antes = max((q["t"] for q in trecho if q["t"] < inicio["t"]), default=voto["t"])
    cliques = [a for a in acoes if a["tipo"] == "clique" and antes < a["t"] <= painel["t"]]
    if len(cliques) != 1:
        return "pendente", None, "Não foi possível separar um único clique na seleção."
    clique = cliques[0]
    if clique["t"] < inicio["t"]:
        return "pendente", None, "O clique antecede a primeira seleção visível."
    for nome in ("ligado", "verde", "ficha", "selecao"):
        x, y, w, h = REFERENCIAS[nome][1]
        if x <= clique["x"] < x + w and y <= clique["y"] < y + h:
            return "bloqueado", None, "O clique coincide com um controle da interface."
    t = clique["t"]
    delta = t - compra["t"]
    if any(q["t"] == t for q in trecho):
        return "pendente", None, "O relógio não separa a foto do clique."
    if delta < 0:
        return "bloqueado", delta, f"A oportunidade surgiu {abs(delta)} ms depois do clique."
    if any(not disponivel(q) or terminou(q) or ha_painel(q)
           for q in trecho if compra["t"] <= q["t"] < t):
        return "bloqueado", None, "A condição deixou de valer antes do clique."
    return "observado", delta, f"Condição completa {delta} ms antes do clique. Painel visível {painel['t'] - t} ms depois."


def ritmos(fotos, acoes, originais):
    linhas = []
    for intervalo in (0, 300, 600, 1000):
        eventos, motivo = observar(fotos, intervalo)
        estado, diferenca, resumo = conferir_clique(eventos, fotos, acoes, originais)
        if motivo:
            diferenca = None
            resumo = motivo
            estado = "bloqueado" if "compra" in eventos or "painel" in eventos else "pendente"
        simples = eventos.get("preco_isolado")
        completa = eventos.get("compra")
        linhas.append(dict(intervalo=intervalo, estado=estado, resumo=resumo, antecedencia=diferenca,
                           precoIsolado=simples["t"] if simples else None,
                           proposta=completa["t"] if completa else None,
                           descartouPreco=not disponivel(simples) if simples else None))
        if intervalo == 0:
            completos = eventos
    return completos, linhas
