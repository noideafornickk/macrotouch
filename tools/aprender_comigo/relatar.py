"""Constrói a trilha auditável. Sinais isolados não liberam uma etapa bloqueada."""

from itertools import groupby

from estrategias import (associar_alvos, CUSTO_BRONZE, CUSTO_SOUL, formacao_estavel,
                         par_estavel, REFORCOS, UNIDADES)
from inicio import continua, ha_painel, painel_star, viu


def _etapa(chave, titulo, estado, resumo, criterio, *provas):
    itens = {}
    for q, nota in provas:
        if q is None:
            continue
        if q["n"] in itens:
            itens[q["n"]]["nota"] += " " + nota
            continue
        itens[q["n"]] = dict(foto=q["n"], t=q["t"], nota=nota, saldo=q.get("saldo"),
                             onda=q.get("onda"), nivel=q.get("nivel") if q.get("unidade") else None,
                             niveisVisiveis=q.get("niveisVisiveis") if q.get("gerente") else None)
        if q.get("lista"):
            itens[q["n"]]["linhas"] = q["lista"]["linhas"]
        if q.get("cinco_entrada") and q.get("centros"):
            itens[q["n"]]["centros"] = q["centros"]
    return dict(id=chave, titulo=titulo, estado=estado, resumo=resumo,
                criterio=criterio, evidencias=sorted(itens.values(), key=lambda i: i["t"]))


def _preparo(ev, ritmos, cenas):
    ok = "voto" in ev and "chegada" in ev
    if "ativar" in ev:
        resumo = ("Auto-skip desligado. Sugerir uma vez e aguardar o verde." if "ligado" not in ev
                  else "O Auto-skip estava desligado e depois ficou verde.")
    elif "ligado" in ev:
        resumo = "O Auto-skip já estava ligado. Preservar a escolha."
    else:
        resumo = "A sequência de preparação ficou incompleta."
    chegada = ev.get("chegada")
    selecionada = chegada is not None and viu(chegada, "selecao")
    etapas = [_etapa("preparo", "Preparar a rodada", "observado" if ok else "pendente", resumo,
                     "Esperar a votação, conferir o Auto-skip e aguardar o aviso de chegada.",
                     (ev.get("reinicio"), "Play Again da partida anterior."),
                     (ev.get("voto"), "Cartão do nível 5 disponível. A imagem sozinha não confirma o voto."),
                     (ev.get("ativar"), "Auto-skip desligado."),
                     (ev.get("ligado"), "Auto-skip ligado."),
                     (chegada, "Unidade já selecionada. Evitar nova seleção." if selecionada
                      else "Chegada dos inimigos. Procurar a seleção da primeira unidade."))]
    compra = ev.get("compra")
    painel = ev.get("painel")
    apos = next((q for q in cenas if compra and painel and compra["t"] < q["t"] < painel["t"]), None)
    recusada = ev.get("recusada")
    isolado = ev.get("sem_selecao")
    etapas.append(_etapa("compra", "Primeira Star Fruit", ritmos[0]["estado"], ritmos[0]["resumo"],
                         "Exigir seleção, contador em zero e preço mais parecido com o verde do que com o vermelho. Se legível, exigir saldo de $500 ou mais. "
                         "Propor uma única vez e aguardar o painel por até 2,5 s.",
                         (compra, "Primeira oportunidade com todas as condições visíveis."),
                         (isolado, "O recorte verde já atingiu o limiar sem uma seleção visível."),
                         (recusada, "O recorte verde atingiu o limiar sem reunir as demais condições."),
                         (apos, "Ainda aguardando o painel. A sugestão não se repete."),
                         (painel, "Painel da Star Fruit. A posição exata ainda requer conferência.")))
    return etapas


def _realocacao(cenas, defesa, acoes, originais):
    """Se houver uma venda possível, separar os indícios da identidade da planta."""
    ev = defesa["eventos"]
    if not originais or "star" not in ev or "fileira" not in ev:
        return []
    limite = min(q["t"] for k, q in ev.items() if k in ("fileira", "ramo", "reforcos"))
    if defesa["bloqueio"] and defesa["bloqueio"]["t"] <= limite:
        return []
    comandos = [a for a in acoes if ev["star"]["t"] < a["t"] < limite and a["tecla"] == "X"]
    if len(comandos) != 1:
        return []
    t = comandos[0]["t"]
    antes = next((q for q in reversed(cenas) if q["t"] < t), None)
    depois = next((q for q in cenas if q["t"] >= t), None)
    if not antes or not depois or not painel_star(antes) or depois["t"] == t:
        return []
    if not continua(antes, depois) or ha_painel(depois):
        return []
    return [(antes, "Star Fruit selecionada antes de X. Conferir se era a unidade temporária."),
            (depois, "O painel fechou. Isso não comprova uma venda.")]


def _evolucao_estrelas(defesa, antecipacao):
    ev, linhas = defesa["eventos"], defesa["linhas"]
    pronta = ev.get("cinco_max")
    indicio = ev.get("saldo_confirmado")
    if pronta:
        estado = "observado" if antecipacao is not None else "pendente"
        resumo = "Cinco Star Fruits no nível 5 e saldo para a Bronze e a Soulshard."
        if antecipacao is None:
            resumo += " Faltou comprovar que esse sinal veio antes da escolha da Bronze."
    elif len(linhas) == 5:
        estado = "pendente"
        resumo = "As cinco linhas mostraram nível 5. Faltou confirmar o saldo para os dois reforços."
    elif indicio:
        estado = "estimado"
        resumo = "Saldo de pelo menos $40 mil e duas linhas no nível 5. Ainda faltam níveis para confirmar."
        if antecipacao is None:
            resumo += " A ordem em relação à tecla 2 ficou inconclusiva."
    else:
        estado = "pendente"
        resumo = ("A rolagem não confirmou as cinco Star Fruits no nível 5. "
                  "Confira o início, o meio e o fim do Manager na mesma abertura.")
    if antecipacao is not None:
        segundos = f"{antecipacao / 1000:.3f}".replace(".", ",")
        resumo += f" O sinal apareceu {segundos} s antes da tecla 2. O ganho de tempo ainda precisa de prova."
    provas = [(ev.get("geral"), "Auto geral visível.")]
    if not pronta:
        provas.extend([(ev.get("duas"), "Duas Star Fruits visíveis no nível 5."),
                       (ev.get("queda"), "O saldo caiu mesmo com duas linhas no máximo.")])
    por_foto = {}
    for i, foto in sorted(linhas.items()):
        por_foto.setdefault(foto["n"], (foto, []))[1].append(str(i))
    for foto, indices in por_foto.values():
        provas.append((foto, "Posições contabilizadas no nível 5 — " + " e ".join(indices) + "."))
    custo = f"{CUSTO_BRONZE + CUSTO_SOUL:,}".replace(",", ".")
    etapa = _etapa("espera", "Evolução das Star Fruits", estado, resumo,
                   f"Conferir cinco posições distintas no nível 5, com Auto geral e saldo de pelo menos ${custo}. "
                   "Usar a rolagem de uma única abertura por até 5 s. Uma posição repetida só conta uma vez.",
                   *provas, (pronta, "Saldo suficiente para os dois reforços."),
                   (ev.get("saldo_inicial"), "Início do indício financeiro."),
                   (indicio, "Saldo sem queda por pelo menos 800 ms. Conferir as linhas que faltam."))
    etapa["linhasMaximas"] = sorted(linhas)
    return etapa


def _auto_geral(lotes):
    criterio = ("Conferir a mudança de desligado para ligado na mesma abertura do Manager. "
                "Ver o botão verde ao reabrir o painel não confirma outra ativação.")
    if not lotes:
        yield _etapa("geral", "Auto Upgrade geral", "pendente", "Faltou confirmar o Auto geral.", criterio)
    for antes, depois in lotes:
        resumo = ("O Auto Upgrade passou de desligado para ligado." if antes else
                  "O Auto Upgrade já apareceu ligado. Não foi possível ver quando mudou.")
        etapa = _etapa("geral", "Auto Upgrade geral", "observado", resumo, criterio,
                       (antes, "Botão desligado na mesma abertura do Manager."),
                       (depois, "Botão ligado no Manager."))
        etapa["ativacao"] = antes is not None
        yield etapa


def _defesa(defesa, antecipacao, realocacao):
    ev, unidades = defesa["eventos"], defesa["unidades"]
    ramo = defesa["estrategia"]
    fileira = ev.get("fileira")
    anterior = ev.get("anterior_fileira")
    tardia = fileira and any(q["t"] <= fileira["t"] for u, q in unidades.items() if u != "star")
    estavel = formacao_estavel(defesa)
    if estavel:
        resumo = "Cinco posições distintas compatíveis com Star Fruits se mantiveram na entrada."
    elif tardia:
        resumo = "A formação só ficou visível depois de outras unidades. Confira a ordem inicial."
    else:
        resumo = "Faltaram duas fotos próximas e nítidas da mesma formação na entrada."
    if realocacao:
        resumo += " Há uma possível realocação. Confira o painel antes e depois da tecla X."
    provas = [(anterior, "Foto anterior à confirmação visual."),
              (fileira, "Cinco posições compatíveis. Conferir a formação.")]
    parcial = ev.get("parcial") if tardia or not fileira else None
    if parcial:
        nota = f"Possíveis Star Fruits visíveis na entrada — {len(parcial['centros'])}. Confira a foto."
        provas_iniciais = [(parcial, nota)]
    else:
        provas_iniciais = [] if tardia else provas
    etapas = [_etapa("defesa", "Defesa na entrada", "observado" if estavel else "pendente",
                     resumo, "Conferir cinco centros estáveis em duas fotos diferentes, sem exigir uma fileira fixa. "
                     "A formação não identifica qual unidade realocar. Nenhuma venda é proposta.",
                     *realocacao, *provas_iniciais)]
    if parcial:
        for p in etapas[0]["evidencias"]:
            if p["foto"] == parcial["n"]:
                p["centros"] = parcial["centros"]
    if ramo == "star":
        evolucao = _evolucao_estrelas(defesa, antecipacao)
        inicio = etapas[0]["evidencias"]
        indicios = evolucao["evidencias"]
        # Só a confirmação da defesa permite avaliar a evolução das cinco.
        # O Auto anterior já tem cartão próprio. Se houve uma leitura parcial
        # de níveis, preservá-la junto à foto que delimita essa revisão.
        if inicio and indicios and indicios[-1]["t"] < inicio[-1]["t"]:
            if "duas" in ev or evolucao["linhasMaximas"]:
                indicios.append(dict(inicio[-1], nota="Defesa na entrada. Os níveis vistos antes exigem nova conferência."))
            else:
                indicios.clear()
        etapas.append(evolucao)
    pares = sorted(((q, UNIDADES[k]) for k, q in unidades.items() if k in ("bronze", "soul")),
                   key=lambda par: par[0]["t"])
    etapas.append(_etapa("dupla", "Bronze e Soulshard", "observado" if len(pares) == 2 else "pendente",
                         " → ".join(nome for _, nome in pares) or "Sem identificação da dupla.",
                         "Conferir cada retrato separadamente. A ordem dos painéis é observada, a ordem de compra é uma hipótese.",
                         *((q, nome + " no painel individual.") for q, nome in pares)))
    if ramo == "bronze":
        maxima = ev.get("antes_reforcos")
        confirmado = (maxima and "individual" in ev and ev["individual"]["t"] < maxima["t"]
                      and "interrompeu_auto" not in ev)
        niveis = [(foto, f"Nível {nivel} da Bronze.") for nivel, foto in defesa["niveis"].items()
                  if nivel != 5 and (not maxima or foto["t"] < maxima["t"])]
        etapas.append(_etapa("espera", "Evolução da Bronze", "observado" if confirmado else "pendente",
                             "O nível 5 apareceu antes dos reforços." if confirmado else
                             "Não há prova de evolução automática até o máximo antes dos reforços.",
                             "Exigir a Bronze selecionada, Auto individual, nível atual 5 e painel final. "
                             "Um 5 na coluna da próxima melhoria não basta.",
                             *niveis,
                             (ev.get("individual"), "Melhoria automática individual ligada."),
                             (ev.get("interrompeu_auto"), "Auto desligado antes da confirmação."),
                             (ev.get("maximo"), "Nível máximo identificado no painel da Bronze.")))
    if not ramo:
        etapas.append(_etapa("espera", "Evolução", "pendente", "Estratégia indeterminada.",
                             "Rever a ordem do Manager e dos painéis individuais."))
    reforcos = sorted(((q, UNIDADES[k]) for k, q in unidades.items() if k in REFORCOS),
                      key=lambda par: par[0]["t"])
    etapas.append(_etapa("reforcos", "Outras unidades", "observado" if len(reforcos) == len(REFORCOS) else "pendente",
                         f"{len(reforcos)} de {len(REFORCOS)} tipos de reforço apareceram em painéis.",
                         "Cada retrato identifica um tipo. A contagem de unidades e a posição de cada uma precisam de revisão.",
                         *((q, nome) for q, nome in reforcos)))
    pos = 1 if ramo == "star" else len(etapas)
    etapas[pos:pos] = _auto_geral(defesa["lotes"])
    if tardia:
        etapas.append(_etapa("formacao-tardia", "Formação posterior",
                             "observado" if par_estavel(defesa) else "pendente",
                             "As cinco posições só apareceram juntas após outros reforços.",
                             "Esta leitura não confirma a formação inicial nem libera projeções.", *provas))
    return etapas


def _fim(ev, alvos, grupos, pares, originais, bloqueio):
    alvo_ok = len(pares) == len(grupos) == 6
    resumo = f"Sequências de T — {len(grupos)}. Aparições de Strongest — {len(alvos)}. "
    resumo += (f"Correspondências no tempo — {len(pares)}." if originais
               else "Sem horários originais para vincular os toques.")
    vinculadas = set(pares)
    prioridade = _etapa("alvos", "Prioridade de ataque", "observado" if alvo_ok else "pendente",
                        resumo, "Conferir Strongest em Witchleaf ou Transfiguration. Uma sequência pode agir "
                        "sobre a mesma unidade mais de uma vez. Evitar contar teclas como confirmação.",
                        *((q, UNIDADES[q["unidade"]] + " com Strongest" +
                           (" logo após os toques." if q["n"] in vinculadas else
                            " sem vínculo confirmado com T.")) for q in alvos))
    for prova in prioridade["evidencias"]:
        prova["aposT"] = prova["foto"] in vinculadas if originais else None
    titulo, botao = ev.get("resultado"), ev.get("botao")
    confirmado = titulo and botao and ev.get("vitoria_confirmada") == botao and not bloqueio
    if confirmado:
        ms = botao["t"] - titulo["t"]
        resumo = f"Entre as primeiras leituras do título de vitória e de Play Again passaram {ms/1000:.3f} s.".replace(".", ",", 1)
    elif botao and viu(botao, "derrota") and (titulo or viu(botao, "vitoria")):
        resumo = "Os sinais de vitória e derrota entraram em conflito."
    elif ev.get("derrota") and not titulo and botao and not viu(botao, "vitoria"):
        resumo = "Botão compatível com derrota. Falta confirmar o resultado."
    elif titulo and botao and titulo["t"] == botao["t"]:
        resumo = "O título e o botão apareceram juntos. Não foi possível estabelecer a ordem."
    elif titulo and botao:
        resumo = "Faltou uma sequência contínua de vitória até o botão de reinício."
    else:
        resumo = "A transição do resultado até o botão está incompleta."
    nota = ("Sinal de botão de derrota. Confira a imagem." if botao and viu(botao, "derrota")
            else "Play Again visível. O botão sozinho não prova o reinício.")
    final = _etapa("fim", "Resultado e botão de reinício", "observado" if confirmado else "pendente",
                   resumo, "Conferir o título de vitória até Play Again aparecer em uma foto posterior. "
                   "A volta ao mapa é avaliada separadamente em Deslocamento.",
                   (titulo, "Título de vitória."), (botao, nota))
    return prioridade, final


def _antecipacao(defesa, acoes, originais):
    """Ações só entram depois da estimativa. A tecla 2 é específica deste conjunto."""
    ev, bronze = defesa["eventos"], defesa["unidades"].get("bronze")
    observado = ev.get("cinco_max") or ev.get("saldo_confirmado")
    if not originais or not observado or not bronze:
        return None
    if defesa["bloqueio"] and defesa["bloqueio"]["t"] <= bronze["t"]:
        return None
    inicio, sinal = ev["star"]["t"], observado["t"]
    teclas = [a["t"] for a in acoes if inicio <= a["t"] < bronze["t"] and a["tecla"] == "2"]
    if len(teclas) == 1 and sinal < teclas[0]:
        return teclas[0] - sinal
    return None


def _intercalar(etapas):
    """Defesa, Auto e espera ficam na hora da última foto de cada etapa.

    Só a última parte de uma série exige a meta global. Uma etapa sem
    evidência mantém seu lugar de revisão, sem inventar uma hora para ela.
    """
    eventos = []
    anterior = -1
    for indice, etapa in enumerate(etapas):
        provas = etapa["evidencias"]
        if etapa["id"] in ("reforcos", "dupla", "alvos") and provas:
            eventos.extend((p["t"], indice, p) for p in provas)
        else:
            eventos.append((provas[-1]["t"] if provas else anterior, indice, None))
        # Uma reativação tardia não pode deslocar uma pausa sem fotos.
        if provas and (etapa["id"] != "geral" or anterior == -1):
            anterior = provas[-1]["t"]
    eventos.sort(key=lambda evento: evento[0])
    # Cada ativação é independente mesmo quando não houve outro painel entre as duas.
    contagens = {}
    for indice, grupo in groupby(eventos, key=lambda evento: evento[1]):
        bloco = list(grupo)
        etapa = etapas[indice]
        chave = etapa["id"]
        parte = etapa.copy()
        contagens[chave] = numero = contagens.get(chave, 0) + 1
        if numero > 1:
            parte["id"] = f"{chave}-{numero}"
            parte["titulo"] += f" · {numero}"
        if bloco[0][2] is not None and len(bloco) < len(etapa["evidencias"]):
            parte["evidencias"] = [p for _, _, p in bloco]
            ultima = bloco[-1][2] is etapa["evidencias"][-1]
            estado_local = "observado"
            if chave == "alvos":
                associadas = sum(p["aposT"] is True for p in parte["evidencias"])
                texto = f"Aparições de Strongest neste trecho — {len(bloco)}. "
                texto += ("Sem horários originais para vincular os toques." if parte["evidencias"][0]["aposT"] is None else
                          f"Vínculos com T confirmados — {associadas}.")
                if not associadas:
                    estado_local = "pendente"
            else:
                texto = "Neste trecho — " + " → ".join(p["nota"].rstrip(".") for p in parte["evidencias"]) + "."
            if ultima:
                texto += " Na rodada — " + etapa["resumo"]
            if not ultima or estado_local == "pendente":
                parte["estado"] = estado_local
            parte["resumo"] = texto
        yield parte


def _trilha(etapas, bloqueio=None):
    """A ordem sugerida é revisável. Uma lacuna de evidência não é preenchida por eventos futuros."""
    parada = None
    for i, etapa in enumerate(etapas):
        etapa["seguinte"] = etapas[i+1]["id"] if i+1 < len(etapas) else None
        if (not parada and bloqueio and any(p["t"] >= bloqueio["t"] for p in etapa["evidencias"])):
            etapa["estado"] = "bloqueado"
            etapa["resumo"] = "A leitura foi interrompida antes de reunir as evidências. " + etapa["resumo"]
        if parada:
            etapa["vinculo"] = "isolado"
        elif etapa["estado"] == "observado":
            etapa["vinculo"] = "acompanhado"
        else:
            etapa["vinculo"] = "pausa"
            parada = etapa["titulo"]
    return parada


def descrever(numero, sessao, cenas, inicio, ritmos, defesa):
    originais = bool(sessao["relogio"].get("originais"))
    acoes = sessao["acoes"]
    voto = defesa["eventos"].get("voto")
    trecho = [a for a in acoes if voto and voto["t"] <= a["t"] <= defesa["fim"]]
    grupos, pares = associar_alvos(trecho, defesa["alvos"], originais, defesa["bloqueio"])
    etapas = _preparo(inicio, ritmos, cenas)
    antecipacao = _antecipacao(defesa, trecho, originais)
    realocacao = _realocacao(cenas, defesa, trecho, originais)
    decisoes = _defesa(defesa, antecipacao, realocacao)
    prioridade, final = _fim(defesa["eventos"], defesa["alvos"], grupos, pares, originais, defesa["bloqueio"])
    etapas.extend(_intercalar([*decisoes, prioridade]))
    etapas.append(final)
    parada = _trilha(etapas, defesa["bloqueio"])
    evolucao = next(e for e in etapas if e["id"] == "espera")
    if defesa["estrategia"] and "ramo" in defesa["eventos"] and not defesa["bloqueio"]:
        inicio_espera = defesa["eventos"]["ramo"]["t"]
        limite = defesa["eventos"].get("reforcos", {}).get("t", defesa["fim"])
        if defesa["estrategia"] == "star":
            limite = defesa["unidades"].get("bronze", {}).get("t", limite)
        # Usar a maior pausa que atravessa a janela da evolução, sem
        # confundir o longo período após o último comando com o preparo.
        pausas = [a for a in trecho if a["t"] < limite and a["t"] + a["duracao"] + a["pausa"] > inicio_espera
                  and a["t"] + a["duracao"] + a["pausa"] <= limite
                  and a["pausa"] >= 10000 and a is not acoes[-1]]
        if pausas:
            pausa = max(pausas, key=lambda a: a["pausa"])
            evolucao["esperaGravada"] = dict(passo=pausa["n"], ms=pausa["pausa"])
    alertas = ["Após a primeira pausa, as etapas são observações isoladas." if parada else
               "O percurso foi observado nas fotos. O comportamento ao vivo ainda precisa de revisão."]
    if any(q.get("quebra") for q in cenas):
        alertas.append("A captura foi interrompida. Fotos separadas pela interrupção não confirmam uma sequência.")
    if defesa["bloqueio"] and not defesa["bloqueio"].get("quebra"):
        alertas.append("Uma lacuna ou troca de rodada interrompeu o acompanhamento. Não encadear os trechos separados.")
    if not originais:
        alertas.append("Horários de ação reconstruídos. Não usar para avaliar precisão em milissegundos.")
    if defesa["estrategia"] == "star" and len(defesa["linhas"]) < 5:
        alertas.append("O saldo é uma pista. A leitura do Manager ficou incompleta.")
    if sessao["relogio"].get("incerto"):
        alertas.append("Alguns intervalos físicos não puderam ser reconstruídos com segurança.")
    if parada:
        interrompida = next(e for e in etapas if e["vinculo"] == "pausa")
        interrompida["revisao"] = {
            "preparo": "A votação e o início da onda aparecem por inteiro?",
            "compra": "Há uma foto com o preço disponível antes do clique e outra com o painel depois?",
            "defesa": "A unidade temporária foi realocada e as cinco Star Fruits ficaram na entrada?",
        }.get(interrompida["id"], "As evidências mostram a condição completa?")
    if defesa["estrategia"] == "star" and evolucao["estado"] != "observado":
        if len(defesa["linhas"]) < 5:
            evolucao["revisao"] = "A rolagem mostra o nível das cinco Star Fruits na mesma abertura?"
        elif "cinco_max" not in defesa["eventos"]:
            evolucao["revisao"] = "O saldo para os dois reforços já estava visível nessa abertura?"
        else:
            evolucao["revisao"] = "O sinal apareceu antes de selecionar a Bronze?"
    elif defesa["estrategia"] == "bronze" and evolucao["estado"] != "observado":
        evolucao["revisao"] = "A Bronze terminou de evoluir antes dos outros reforços?"
    estrategia = {"bronze": "Bronze cedo", "star": "Star Fruits primeiro"}.get(defesa["estrategia"], "Indefinida")
    return dict(titulo=f"Rodada {numero}", papel="Calibração" if numero <= 3 else "Comparação",
                estrategia=estrategia, duracao=sessao["relogio"]["fim"] if originais else cenas[-1]["t"],
                fotos=len(cenas), acoes=len(acoes), originais=originais, alertas=alertas,
                falhas=sum(not q["notas"] for q in cenas), lacunas=sessao["lacunas"],
                etapas=etapas, ritmos=ritmos,
                metas=dict(prioridades=len(defesa["alvos"]), grupos=len(grupos), pares=len(pares) if originais else None,
                           ativacoesGerais=(sum(antes is not None for antes, _ in defesa["lotes"])
                                           if defesa["lotes"] else None),
                           primeiraPausa=parada, antesDaBronze=antecipacao,
                           saldosLidos=sum(q.get("saldo") is not None for q in cenas),
                           ondasLidas=sum(q.get("onda") is not None for q in cenas),
                           esperaFinal=acoes[-1]["pausa"], antecedencia=ritmos[0]["antecedencia"]))
