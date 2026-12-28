"""Projeção retrospectiva de pontos da entrada, fora da trilha de execução."""

from bisect import bisect_left
from contextlib import ExitStack
from math import dist

from deslocamento import RAIO_FLOR, estimar, medir_terreno, na_margem
from estrategias import formacao_estavel
from formacao import TOLERANCIA, terreno_livre
from inicio import LACUNA, continua, ha_painel, painel_star, terminou, viu, vitoria_continua
from visao import _abrir, jpeg_conferido


PRAZO_REINICIO = 30_000
JANELA_TERRENO = 5_000
MINIMO_ESTAVEL = 2_000


def _perto(ponto, centros):
    return [i for i, c in enumerate(centros or ()) if dist(c, ponto) <= RAIO_FLOR]


def _plantios(cenas, acoes, primeira, fileira, antes):
    """Só associa cliques com seleção anterior, painel posterior e flor persistente."""
    tempos = [q["t"] for q in cenas]
    pontos = {}
    for i, acao in enumerate(acoes):
        t = acao["t"]
        if t >= fileira["t"]:
            break
        if (not i or acao["tipo"] != "clique" or t <= primeira["t"]
                or not na_margem(acao["x"], acao["y"])):
            continue
        ponto = acao["x"], acao["y"]
        indices = _perto(ponto, fileira["centros"])
        if not indices:
            continue
        if len(indices) != 1 or indices[0] in pontos:
            return []
        anterior = acoes[i - 1]
        pos = bisect_left(tempos, t)
        if not 0 < pos < len(cenas) or tempos[pos] == t:
            return []
        previa = cenas[pos - 1]
        limite = min(acoes[i + 1]["t"], fileira["t"]) if i + 1 < len(acoes) else fileira["t"]
        if (anterior["tecla"] != "1" or not anterior["t"] < previa["t"] < t
                or previa.get("quebra") or t - previa["t"] > LACUNA or not viu(previa, "selecao")
                or ha_painel(previa) or previa.get("gerente") or terminou(previa)
                or previa.get("centros") is None or viu(previa, "nivel")
                or _perto(ponto, previa["centros"])):
            return []
        for j in range(pos, len(cenas)):
            depois = cenas[j]
            if (depois["t"] >= limite or depois["t"] - t > LACUNA
                    or depois.get("quebra") or not depois["notas"] or terminou(depois) or depois.get("gerente")):
                break
            if painel_star(depois):
                proximas = _perto(ponto, antes.get("centros"))
                if (len(proximas) != 1 or dist(fileira["centros"][indices[0]],
                                                 antes["centros"][proximas[0]]) > TOLERANCIA):
                    return []
                pontos[indices[0]] = acao
                break
            if ha_painel(depois):
                break
        if indices[0] not in pontos:
            return []
    return list(pontos.values())


def _transicao(cenas, resultado, botao):
    """Uma vitória observada até o botão. Não atravessar outra rodada."""
    if not resultado or not botao or resultado["n"] < 2:
        return None
    antes, depois = cenas[resultado["n"] - 2], botao
    if (not terreno_livre(antes) or antes.get("gerente") or not continua(antes, resultado)
            or not vitoria_continua(cenas[resultado["n"] - 1:botao["n"]])):
        return None
    # Preferir a foto seguinte se o mesmo resultado continua à vista.
    if botao["n"] < len(cenas):
        q = cenas[botao["n"]]
        if (continua(botao, q) and viu(q, "resultado") and viu(q, "vitoria")
                and not viu(q, "derrota") and not viu(q, "nivel")):
            depois = q
    return antes, botao, depois


def _reinicio(cenas, botao):
    """Acompanhar uma só votação e o trecho livre seguinte, inclusive após a primeira dupla."""
    anterior = botao
    voto = None
    livres = []
    saiu_do_resultado = saiu_do_voto = False
    for q in cenas[botao["n"]:]:
        # O prazo para voltar ao mapa conta da primeira aparição do botão.
        # Uma volta tardia ainda dá direito à janela de observação inteira.
        limite = livres[0]["t"] + JANELA_TERRENO if livres else botao["t"] + PRAZO_REINICIO
        if q["t"] > limite:
            break
        if not q["notas"] or not continua(anterior, q) or viu(q, "derrota"):
            return None
        anterior = q
        ligado, desligado = viu(q, "ligado"), viu(q, "desligado")
        chegada, nivel = viu(q, "chegada"), viu(q, "nivel")
        if (ligado and desligado) or (chegada and (not voto or nivel)):
            return None
        if terminou(q):
            if saiu_do_resultado or nivel:
                return None
            continue
        saiu_do_resultado = True
        if ha_painel(q) or q.get("gerente") or viu(q, "plantio") or viu(q, "selecao"):
            return None
        if nivel:
            if saiu_do_voto:
                return None
            voto = q
            continue
        if not voto:
            continue
        saiu_do_voto = True
        if not (ligado or desligado or chegada):
            if livres:
                return None
            continue
        # Cópias não renovam a cobertura da última imagem independente.
        if livres and not continua(livres[-1], q):
            return None
        if not q.get("repetida"):
            livres.append(q)
    if len(livres) >= 3 and livres[-1]["t"] - livres[0]["t"] >= MINIMO_ESTAVEL:
        return voto, livres
    return None


def _trecho_curto(cenas):
    """Só a primeira vitória, em coleta explicitamente iniciada antes do fim."""
    titulo = None
    for i, q in enumerate(cenas):
        if (not q["notas"] or q.get("quebra") or viu(q, "nivel") or viu(q, "derrota")
                or (i and not continua(cenas[i - 1], q))):
            return None
        if viu(q, "resultado"):
            titulo = titulo or q
        if viu(q, "vitoria"):
            return _transicao(cenas, titulo, q)
    return None


def _persistencia(imagem, livres, abrir):
    """Conferir o intervalo inteiro sem manter em memória todas as fotos da nova rodada."""
    verticais = []
    for i, q in enumerate(livres):
        foto = abrir(q)
        if foto is None:
            return dict(estado="pendente", motivo="Uma foto do reinício mudou ou ficou indisponível."), livres
        with foto:
            medida = medir_terreno(imagem, foto)
        if medida["estado"] != "estimado":
            # O primeiro quadro pode ainda estar coberto pela transição.
            # Nunca retirar uma medida válida ou pular uma falha no meio.
            if i == 0 and len(medida["pista"]) < 5:
                continue
            return dict(estado="pendente", motivo=f"A foto {q['n']} não permitiu medir a pista."), livres
        verticais.append(medida["vertical"])
    trecho = livres[len(livres) - len(verticais):]
    if len(trecho) < 3 or trecho[-1]["t"] - trecho[0]["t"] < MINIMO_ESTAVEL:
        return dict(estado="pendente", motivo="Faltaram fotos após a transição da votação."), trecho
    if max(verticais) - min(verticais) > 1:
        return dict(estado="pendente", motivo="A altura da pista variou mais de 1 px na nova rodada."), trecho
    intervalo = trecho[-1]["t"] - trecho[0]["t"]
    motivo = (f"Altura da pista conferida em {len(trecho)} fotos ao longo de {intervalo} ms. "
              "Uma transição isolada ainda não mostra se o efeito se acumula.")
    return dict(estado="estimado", verticais=[verticais[0], verticais[-1]], motivo=motivo), trecho


def experimentar(sessao, cenas, defesa, trecho_curto=False):
    """Medição local. Não altera as cenas, os passos nem o estado do percurso."""
    evidencias = []

    def pendente(motivo):
        return dict(estado="pendente", motivo=motivo, evidencias=evidencias,
                    pontos=[], pista=[], referencias=[])

    ev = defesa["eventos"]
    if defesa["bloqueio"]:
        return pendente("Uma interrupção impede atribuir a vitória à mesma rodada.")
    if trecho_curto:
        if any(k in ev for k in ("star", "resultado", "botao")):
            return pendente("A gravação inclui outra partida. Use a análise de rodada completa.")
        par = _trecho_curto(cenas)
    else:
        par = _transicao(cenas, ev.get("resultado"), ev.get("botao"))
    if not par:
        return pendente("É preciso ver o terreno, a vitória e o botão de reinício na mesma sequência.")
    antes, botao, depois = par
    for q, descricao in ((antes, "Antes da vitória."), (depois, "Com o botão de reinício visível.")):
        evidencias.append(dict(foto=q["n"], t=q["t"], nota=descricao))
    plantios = []
    fileira = ev.get("fileira")
    if trecho_curto:
        motivo = "Primeira vitória do trecho curto. A medição é independente do percurso de defesa."
    elif not sessao["relogio"].get("originais"):
        motivo = "Sem horários originais para relacionar cliques e imagens."
    elif not formacao_estavel(defesa) or fileira["t"] >= antes["t"]:
        motivo = "Faltou confirmar a formação em duas fotos antes dos reforços."
    else:
        plantios = _plantios(cenas, sessao["acoes"], ev["star"], fileira, antes)
        motivo = "Não foi possível ligar um clique da margem a uma Star Fruit visível."

    def abrir(q):
        foto = sessao["fotos"][q["n"] - 1]
        jpg = jpeg_conferido(foto)
        return _abrir(foto, jpg) if jpg else None

    with ExitStack() as pilha:
        imagens = []
        for q in (antes, depois):
            imagem = abrir(q)
            if imagem is None:
                return pendente("Uma foto ficou indisponível ou mudou durante a análise.")
            imagens.append(pilha.enter_context(imagem))
        if plantios:
            estimativa = estimar(*imagens, [(a["x"], a["y"]) for a in plantios])
            for ponto, acao in zip(estimativa["pontos"], plantios):
                ponto["passo"] = acao["n"]
        else:
            # A falta de plantios vinculados não apaga a medida da pista.
            # Manter a proposta de clique pendente mesmo com o terreno legível.
            terreno = medir_terreno(*imagens)
            if terreno["estado"] != "estimado":
                motivo += " " + terreno["motivo"]
            estimativa = dict(terreno, estado="pendente", motivo=motivo)
        retorno = _reinicio(cenas, botao)
        if retorno:
            voto, livres = retorno
            if jpeg_conferido(sessao["fotos"][voto["n"] - 1]):
                estimativa["reinicio"], livres = _persistencia(imagens[0], livres, abrir)
            else:
                estimativa["reinicio"] = dict(estado="pendente",
                                              motivo="Uma foto do reinício mudou ou ficou indisponível.")
            for q in (voto, livres[0], livres[-1]):
                evidencias.append(dict(foto=q["n"], t=q["t"],
                                       nota="Votação." if q is voto else "Após a votação."))
    return dict(estimativa, evidencias=evidencias)
