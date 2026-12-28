"""Medição passiva na entrada do mapa. Recebe duas fotos, nunca a janela do jogo."""

from math import dist
from statistics import median

from PIL import Image, ImageChops

from formacao import localizar_flores
from visao import _detalhe, _momentos, _nota


# Ponta do galho, cruz e pedras, da esquerda para a direita. A curva e
# a ponta localizam o galho melhor que a extensão reta sobre a grama
# repetitiva. Manter o HUD e o painel de resultado fora das janelas.
_RECORTES = ((182, 302, 222, 326), (339, 58, 419, 144), (565, 86, 649, 128))
_COLUNAS = (250, 290, 320, 350, 375, 400, 420)
_BUSCA = 10
_LIMITE = 8
RAIO_FLOR = 14


def _visivel(x, y):
    return type(x) is int and type(y) is int and 250 <= x <= 426 and 260 <= y <= 359


def na_margem(x, y):
    """Somente a grama acima da primeira reta, entre as colunas medidas."""
    return _visivel(x, y) and _COLUNAS[0] <= x <= _COLUNAS[-1]


def _janela(imagem, caixa, pedras):
    # O contraste entre grama e galhos é maior em verde menos vermelho.
    # Para as pedras claras usamos a luminância. Manter o contrato RGB de _nota.
    a, b, c, d = caixa
    recorte = imagem.crop((a - _BUSCA, b - _BUSCA, c + _BUSCA, d + _BUSCA))
    if pedras:
        return recorte.convert("L").convert("RGB")
    r, g, _ = recorte.split()
    return ImageChops.subtract(g, r).convert("RGB")


def _encaixe(antes, depois):
    # A borda de busca excede o limite aceito para detectar picos truncados.
    h = _BUSCA
    a, b = antes.width - h, antes.height - h
    modelo = antes.crop((h, h, a, b))
    if _detalhe(modelo) < 10:
        return None
    momentos = _momentos(modelo)
    notas = {}
    for x in range(-h, h + 1):
        for y in range(-h, h + 1):
            trecho = depois.crop((h + x, h + y, a + x, b + y))
            notas[x, y] = _nota(modelo, momentos, trecho)
    melhor = max(notas.values())
    picos = [(x, y) for (x, y), nota in notas.items() if nota == melhor]
    if melhor < 83 or any(max(abs(x), abs(y)) > _LIMITE for x, y in picos):
        return None
    # _nota é inteira. Evitar um viés para cima e para a esquerda em empates.
    if any(max(eixo) - min(eixo) > 2 for eixo in zip(*picos)):
        return None
    dx, dy = (round(median(eixo)) for eixo in zip(*picos))
    if notas[dx, dy] != melhor:
        # A mediana por eixo pode cair no vão entre dois máximos.
        return None
    # Vizinhos imediatos são o mesmo pico, mas padrões que se repetem
    # alguns pixels adiante não permitem localizar uma correspondência.
    if any(nota > melhor - 5 and max(abs(x - dx), abs(y - dy)) > 2
           for (x, y), nota in notas.items()):
        return None
    return dx, dy


def _referencias(antes, depois):
    for caixa in _RECORTES:
        a, b, c, d = caixa
        primeira = _janela(antes, caixa, caixa == _RECORTES[-1])
        ultima = _janela(depois, caixa, caixa == _RECORTES[-1])
        ida = _encaixe(primeira, ultima)
        if ida is None:
            continue
        volta = _encaixe(ultima, primeira)
        if volta is not None and all(abs(u + v) <= 1 for u, v in zip(ida, volta)):
            yield dict(x=(a + c) // 2, y=(b + d) // 2, dx=ida[0], dy=ida[1])


def _bordas(pixels, x):
    # Uma única passagem grama → pista → grama. Exigir contraste fora
    # da pista e rejeitar recortes atravessados por efeitos ou inimigos.
    verde = {}
    for y in range(360, 441):
        faixa = (pixels[i, y] for i in range(x - 5, x + 6))
        verde[y] = sum(g - r for r, g, _ in faixa) / 11
    if min(verde[360], verde[440]) < 45 or not all(3 <= verde[y] <= 27 for y in (390, 400)):
        return None
    pista = [y for y, diferenca in verde.items() if diferenca <= 30]
    topo, fim = pista[0], pista[-1]
    if (not 365 <= topo <= 388 or not 407 <= fim <= 433
            or not 37 <= fim - topo <= 51 or len(pista) != fim - topo + 1):
        return None
    return topo, fim


def _pista(antes, depois):
    pixels_a, pixels_b = antes.load(), depois.load()
    for x in _COLUNAS:
        a, b = _bordas(pixels_a, x), _bordas(pixels_b, x)
        if a and b:
            yield dict(x=x, superior=a[0], inferior=a[1],
                       dySuperior=b[0] - a[0], dyInferior=b[1] - a[1])


def _horizontal(referencias, x):
    for a, b in zip(referencias, referencias[1:]):
        if a["x"] <= x <= b["x"]:
            fracao = (x - a["x"]) / (b["x"] - a["x"])
            return round(a["dx"] + fracao * (b["dx"] - a["dx"]))
    return None


def _vertical(pista, x):
    # A pista é quase horizontal neste trecho. Só mede a componente vertical.
    locais = [c for c in pista if abs(c["x"] - x) <= 70]
    if len(locais) < 3 or not locais[0]["x"] <= x <= locais[-1]["x"]:
        return None
    return round(median(d for c in locais for d in (c["dySuperior"], c["dyInferior"])))


def _propostas(pontos, referencias, pista, iniciais, finais):
    # As flores conferem a projeção local, sem participar do ajuste.
    usadas_a, usadas_b = set(), set()
    for x, y in pontos:
        dx = _horizontal(referencias, x)
        dy = _vertical(pista, x)
        if dx is None or dy is None or not _visivel(x + dx, y + dy):
            return
        origem = [p for p in iniciais if dist(p, (x, y)) <= RAIO_FLOR]
        destino = [p for p in finais if dist(p, (x + dx, y + dy)) <= RAIO_FLOR]
        if len(origem) != 1 or len(destino) != 1:
            return
        a, b = tuple(origem[0]), tuple(destino[0])
        # A vitória começa em x=441. Recusar centros onde só um pedaço
        # de flor pode estar à mostra, mesmo com o clique na margem.
        if not na_margem(*a) or not na_margem(*b) or max(a[0], b[0]) > 419:
            return
        if (a in usadas_a or b in usadas_b or max(abs(a[0] - b[0]), abs(a[1] - b[1])) > _LIMITE
                or dist((a[0] + dx, a[1] + dy), b) > 3):
            return
        usadas_a.add(a)
        usadas_b.add(b)
        yield dict(x=x, y=y, dx=dx, dy=dy)


def estimar(antes, depois, pontos):
    """Estima pontos quando há confirmação independente pelas flores."""
    if (not isinstance(pontos, (list, tuple)) or not 1 <= len(pontos) <= 5
            or any(not isinstance(p, (list, tuple)) or len(p) != 2 or not na_margem(*p)
                   for p in pontos)):
        return dict(estado="pendente", motivo="Faltam pontos visíveis na margem da entrada.",
                    pontos=[], pista=[], referencias=[])
    return _medir(antes, depois, pontos)


def medir_terreno(antes, depois):
    """Medir o terreno sem depender de flores presentes ou de um clique gravado."""
    return _medir(antes, depois, None)


def _medir(antes, depois, pontos):
    """Uma estimativa em pixels originais por ponto, ou nenhuma na dúvida.

    O chamador fornece pontos de posicionamento já associados à formação.
    A estimativa descreve a transição entre fotos, não a próxima partida.
    """
    referencias, pista = [], []

    def pendente(motivo):
        return dict(estado="pendente", motivo=motivo, referencias=referencias,
                    pista=pista, pontos=[])

    if any(not isinstance(i, Image.Image) or i.size != (1366, 705) or i.mode != "RGB"
           for i in (antes, depois)):
        return pendente("São necessárias duas fotos RGB da janela de 1366 × 705.")
    try:
        pista = list(_pista(antes, depois))
        if len(pista) < 5:
            return pendente("Faltam bordas nítidas da pista nas duas fotos.")
        deltas = [d for c in pista for d in (c["dySuperior"], c["dyInferior"])]
        if max(map(abs, deltas)) > _LIMITE or max(deltas) - min(deltas) > 3:
            return pendente("As bordas da pista mudaram demais ou de forma desigual.")
        referencias = list(_referencias(antes, depois))
        if len(referencias) != len(_RECORTES):
            return pendente("Faltou uma correspondência única da ponta do galho, da cruz ou das pedras.")
        dx = [r["dx"] for r in referencias]
        dy = median(deltas)
        meio = _horizontal(referencias[::2], referencias[1]["x"])
        if (max(dx) - min(dx) > 6 or abs(dx[1] - meio) > 2
                or any(abs(r["dy"] - dy) > 3 for r in referencias)):
            return pendente("As referências do cenário e a pista não sustentam o mesmo ajuste.")
        if pontos is None:
            return dict(estado="estimado", motivo="Comparação do terreno.",
                        referencias=referencias, pista=pista, pontos=[], vertical=dy)
        propostas = list(_propostas(pontos, referencias, pista, localizar_flores(antes),
                                    localizar_flores(depois)))
    except (OSError, ValueError):
        return pendente("Não foi possível ler as duas fotos completas.")
    if len(propostas) != len(pontos):
        return dict(pendente("Faltou apoio local ou a flor não confirmou a posição nas duas fotos."),
                    vertical=dy)
    return dict(estado="estimado", motivo="Estimativa durante a vitória. Nenhum clique foi alterado.",
                referencias=referencias, pista=pista, pontos=propostas, vertical=dy)
