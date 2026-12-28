"""Leitura restrita ao par macro/índice indicado. Não importa ou executa o macro."""

import base64
import hashlib
import json
import re
import struct
from datetime import datetime
from pathlib import Path


def exigir(valido, motivo):
    if not valido:
        raise ValueError(motivo)


def inteiro(valor, minimo, maximo, nome):
    exigir(type(valor) is int and minimo <= valor <= maximo, f"Valor inválido em {nome}.")
    return valor


def ler_json(arquivo, limite):
    exigir(arquivo.is_file() and not arquivo.is_symlink(), f"Arquivo local indisponível ou redirecionado ({arquivo.name}).")
    with arquivo.open("rb") as entrada:
        dados = entrada.read(limite + 1)
    exigir(len(dados) <= limite, "Arquivo muito grande para esta análise.")
    obj = json.loads(dados.decode("utf-8-sig"))
    exigir(isinstance(obj, dict), "Estrutura de gravação desconhecida.")
    return obj, hashlib.sha256(dados).hexdigest()


def _tecla(vk):
    # Use só o código da tecla. Nunca leia texto livre do campo KeyName.
    if 48 <= vk <= 57 or 65 <= vk <= 90:
        return chr(vk)
    if 112 <= vk <= 135:
        return f"F{vk - 111}"
    return {32: "Espaço", 13: "Enter", 9: "Tab", 27: "Esc"}.get(vk, f"VK{vk}")


def _ler_acoes(m, largura, altura):
    exigir(not (m.get("Actions") and m.get("Steps")), "Duas listas de ações no mesmo arquivo.")
    passos = m.get("Actions") or m.get("Steps")
    exigir(isinstance(passos, list) and 0 < len(passos) <= 10000, "Lista de ações vazia ou fora do limite.")
    x0, y0 = (inteiro(m.get(c), -100000, 100000, c) for c in ("WindowLeft", "WindowTop"))
    acoes = []
    for n, raw in enumerate(passos, 1):
        exigir(isinstance(raw, dict) and type(raw.get("Kind")) is int and raw["Kind"] == 0
               and type(raw.get("DurationMs", 0)) is int and raw.get("DurationMs", 0) == 0
               and not raw.get("IsRight")
               and raw.get("Button") in (None, "", "left")
               and not raw.get("Find") and not raw.get("Drag"),
               f"Passo {n} incompatível. Esta versão lê cliques simples e toques de tecla.")
        vk = inteiro(raw.get("KeyVk", 0), 0, 255, "KeyVk")
        pausa = inteiro(raw.get("DelayAfterMs"), 0, 86400000, "DelayAfterMs")
        x = y = None
        if not vk:
            x = inteiro(raw.get("X"), x0, x0 + largura - 1, "X") - x0
            y = inteiro(raw.get("Y"), y0, y0 + altura - 1, "Y") - y0
        acoes.append(dict(n=n, tipo="tecla" if vk else "clique", tecla=_tecla(vk) if vk else "",
                          x=x, y=y, pausa=pausa, duracao=50 if vk else 0))
    return passos, acoes


def _horarios(origem, passos, acoes, ultima_foto):
    """O cache só descreve os comandos originais. Edições invalidam o vínculo."""
    if not isinstance(origem, dict):
        return None
    ini, fim, parada = (origem.get(k) for k in ("Starts", "Ends", "StopMs"))
    if (not isinstance(ini, list) or not isinstance(fim, list)
            or len(ini) != len(passos) or len(fim) != len(passos)
            or type(parada) is not int or not ultima_foto <= parada <= 1200000):
        return None
    assinatura = hashlib.sha256()
    anterior = 0
    for p, t, u in zip(passos, ini, fim):
        if type(t) is not int or type(u) is not int or not anterior <= t <= u <= parada:
            return None
        anterior = t
        # Mesma ordem e formato de MacroFrameTiming.Bind. O leitor já exclui
        # botões direitos, gestos longos e passos de busca.
        campos = [p.get(k, 0) for k in ("Kind", "KeyVk", "KeyScan", "X", "Y", "X2", "Y2")]
        campos.extend((0, p.get("DurationMs", 0), p["DelayAfterMs"]))
        if any(type(v) is not int or not -2147483648 <= v <= 2147483647 for v in campos):
            return None
        assinatura.update(struct.pack("<10i", *campos))
    if origem.get("StepsId") != base64.b64encode(assinatura.digest()).decode("ascii"):
        return None
    livre = 0
    for acao, t, u, proxima in zip(acoes, ini, fim, ini[1:] + [parada]):
        # Um toque de tecla pode terminar com o botão ainda pressionado.
        livre = max(livre, u)
        acao.update(t=t, duracao=u - t, pausa=max(0, proxima - livre))
    return dict(inicio=ini[0], fim=parada, originais=True, ajuste=False, incerto=False)


def _estimar(passos, acoes, fim, cobertura):
    """A foto final é uma amostra, não o instante de parada. Preservar cada pausa."""
    # Recorder conta a viagem até o próximo clique desde a soltura do anterior.
    # Um toque de teclado gravado como Tap perde sua duração física. Quando o
    # trajeto termina no clique e cobre todo o intervalo, recupera-se a soma.
    anterior = -1
    inicio = 0
    tem_inicio = False
    teclas_estimadas = 0
    for i, (p, a) in enumerate(zip(passos, acoes)):
        if a["tipo"] != "clique":
            continue
        trajeto = p.get("Path")
        if (isinstance(trajeto, list) and len(trajeto) >= 3 and len(trajeto) % 3 == 0
                and trajeto[-3:-1] == [p["X"], p["Y"]] and type(trajeto[-1]) is int):
            if i == 0 and 0 <= trajeto[-1] <= fim:
                inicio = trajeto[-1]
                tem_inicio = True
            elif anterior >= 0 and i > anterior + 1:
                tecla = acoes[anterior + 1:i]
                resto = trajeto[-1] - sum(a["pausa"] for a in acoes[anterior:i])
                if 0 < resto < 200 * len(tecla):
                    teclas_estimadas += len(tecla)
                    for k, t in enumerate(tecla):
                        t["duracao"] = resto // len(tecla) + int(k < resto % len(tecla))
        anterior = i

    # A duração física dos cliques curtos desaparece na gravação. Só distribuir
    # o resíduo se compatível com a cadência e a cobertura temporal da série.
    cliques = sum(a["tipo"] == "clique" for a in acoes)
    base = inicio + sum(a["pausa"] + a["duracao"] for a in acoes)
    residuo = fim + 500 - base
    ajustar = cobertura and tem_inicio and cliques > 0 and 0 <= residuo <= 200 * cliques
    duracao = round(residuo / cliques) if ajustar else 0
    tempo = inicio
    for a in acoes:
        a["t"] = tempo
        if a["tipo"] == "clique":
            a["duracao"] = duracao
        tempo += a["pausa"] + a["duracao"]
    return dict(inicio=inicio, fim=tempo, cliquesMs=duracao, teclasAgrupadas=teclas_estimadas,
                ajuste=ajustar, incerto=not ajustar or teclas_estimadas != len(acoes) - cliques
                or abs(tempo - fim) > 2500)


def ler(arquivo: Path):
    arquivo = arquivo.absolute()
    exigir(not arquivo.is_symlink() and arquivo.resolve().parent == arquivo.parent.resolve()
           and arquivo.parent.name.casefold() == "macros" and arquivo.suffix.lower() == ".json",
           "Escolha o JSON original da pasta Macros.")
    m, assinatura = ler_json(arquivo, 32 << 20)
    exigir(m.get("Target") == "desktop" and m.get("CoordinateMode") == "client"
           and m.get("Kind", "steps") == "steps" and not m.get("Camera"),
           "Use uma gravação comum na janela do PC, com imagens.")
    codigo = m.get("FrameRecordingId")
    exigir(isinstance(codigo, str) and re.fullmatch(r"[0-9]{8}-[0-9]{6}-[a-f0-9]{4}", codigo),
           "Sem vínculo válido com fotos. Use o macro original salvo com imagens.")
    datetime.strptime(codigo[:15], "%Y%m%d-%H%M%S")
    raiz = arquivo.parent.parent.resolve(strict=True)
    pasta = raiz / "Gravações" / codigo
    exigir(arquivo.parent.resolve() == raiz / arquivo.parent.name and pasta.resolve() == pasta,
           "As pastas foram redirecionadas.")
    arquivo_indice = pasta / "index.json"
    exigir(not arquivo_indice.is_symlink() and arquivo_indice.resolve().parent == pasta,
           "Índice redirecionado.")
    indice, _ = ler_json(arquivo_indice, 4 << 20)
    exigir(indice.get("Id") == codigo and type(indice.get("Version")) is int
           and indice["Version"] == 1 and isinstance(indice.get("Ended"), str)
           and indice.get("Purpose") == "macro-reference" and indice.get("WhoPlays") == "person"
           and indice.get("Target") == "desktop" and isinstance(m.get("AppProcess"), str)
           and m["AppProcess"] and isinstance(indice.get("AppProcess"), str)
           and m["AppProcess"].casefold() == indice["AppProcess"].casefold(),
           "A sessão está incompleta ou não pertence a este macro.")
    datetime.strptime(indice["Ended"], "%Y-%m-%d %H:%M:%S")
    w, h = (inteiro(m.get(n), 1, 8192, n) for n in ("WindowWidth", "WindowHeight"))
    exigir(w * h <= 16777216 and (w, h) == (indice.get("ReferenceWidth"), indice.get("ReferenceHeight")),
           "A janela da gravação não corresponde à do macro ou excede o limite.")
    passos, acoes = _ler_acoes(m, w, h)
    amostras = indice.get("Shots")
    exigir(isinstance(amostras, list) and 0 < len(amostras) <= 4000, "Índice sem fotos ou fora do limite.")
    total = inteiro(indice.get("Photos"), 1, len(amostras), "Photos")
    fotos = []
    for n, amostra in enumerate(amostras, 1):
        exigir(isinstance(amostra, dict) and (amostra.get("W"), amostra.get("H")) == (w, h),
               f"Dimensão incompatível na foto {n}.")
        t = inteiro(amostra.get("T"), 0, 1260000, "T")
        exigir(not fotos or t > fotos[-1]["t"], "Amostras fora de ordem.")
        f = inteiro(amostra.get("F"), 1, total, "F")
        # RoundRecording reutiliza o último arquivo ou cria o seguinte.
        anterior = fotos[-1]["arquivo"] if fotos else 0
        exigir(f in (anterior, anterior + 1), "Fotos fora da sequência de gravação.")
        jpg = pasta / f"f{f:06d}.jpg"
        exigir(not jpg.is_symlink() and jpg.resolve().parent == pasta, "Foto redirecionada.")
        quebra = amostra.get("BreakBefore", False)
        exigir(type(quebra) is bool, f"Marcador de continuidade inválido na foto {n}.")
        fotos.append(dict(n=n, t=t, arquivo=f, caminho=jpg, largura=w, altura=h, quebra=quebra))
    exigir(fotos[-1]["arquivo"] == total, "Índice não cobre todos os arquivos declarados.")
    saltos = int(fotos[0]["quebra"] or fotos[0]["t"] > 1500) + sum(
        b["quebra"] or b["t"] - a["t"] > 1500 for a, b in zip(fotos, fotos[1:]))
    descartadas = inteiro(indice.get("Skipped", 0), 0, 10000000, "Skipped")
    relogio = _horarios(indice.get("ActionTiming"), passos, acoes, fotos[-1]["t"])
    if relogio is None:
        relogio = _estimar(passos, acoes, fotos[-1]["t"], not saltos and not descartadas and fotos[0]["t"] < 1500)
        if indice.get("ActionTiming") is not None:
            relogio["incerto"] = True
    elif relogio["fim"] - fotos[-1]["t"] > 1500:
        saltos += 1
    return dict(assinatura=assinatura, nome=arquivo.stem, sessao=codigo, processo=m["AppProcess"].casefold(),
                acoes=acoes, fotos=fotos, largura=w, altura=h,
                relogio=relogio, lacunas=saltos, descartadas=descartadas)
