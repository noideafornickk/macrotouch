"""Indício de formação pela aparência das Star Fruits na entrada do mapa."""
from itertools import combinations
from math import dist

from PIL import ImageChops, ImageOps

from inicio import continua, ha_painel, terminou, viu


# Mesmo mapa e zoom aproximado, em 1366 × 705. Exclui barra de unidades,
# saldo, retrato de seleção e Manager. Não pressupõe uma ordem de plantio.
ENTRADA = (215, 177, 675, 477)
TOLERANCIA = 6
SEPARACAO = 22


def _petalas(area):
    r, g, b = area.split()
    minimo = ImageChops.darker(r, g)
    amarelo = ImageChops.subtract(minimo, b).point(lambda v: 255 if v >= 55 else 0)
    equilibrio = ImageChops.difference(r, g).point(lambda v: 255 if v <= 52 else 0)
    luz = minimo.point(lambda v: 255 if v >= 70 else 0)
    return ImageChops.darker(amarelo, ImageChops.darker(equilibrio, luz))


def _componentes(mascara):
    """Conectividade em oito direções. A borda impede unir o fim de uma linha à seguinte."""
    faixa = ImageOps.expand(mascara, 1)
    largura = faixa.width
    vizinhos = (-largura - 1, -largura, -largura + 1, -1, 1, largura - 1, largura, largura + 1)
    dados = bytearray(faixa.tobytes())
    # Não percorrer uma tela saturada de amarelo como se fossem flores.
    if dados.count(255) > 9000:
        return
    i = dados.find(255)
    while i >= 0:
        pilha = [i]
        dados[i] = 0
        pontos = []
        while pilha:
            p = pilha.pop()
            y, x = divmod(p, largura)
            pontos.append((x - 1, y - 1))
            for delta in vizinhos:
                j = p + delta
                if dados[j]:
                    dados[j] = 0
                    pilha.append(j)
        if 65 <= len(pontos) <= 900:
            yield pontos
        i = dados.find(255, i + 1)


def _tem_miolo(pixels, pontos, x, y):
    # No vão de uma seta da pista o piso também é escuro. Contar só a
    # porção cercada nos dois eixos por pétalas da própria candidata.
    petalas = set(pontos)
    direcoes = ((-1, 0), (1, 0), (0, -1), (0, 1))
    cercados = 0
    for i in range(x - 4, x + 5):
        for j in range(y - 3, y + 4):
            if (i, j) in petalas or max(pixels[i, j]) > 76:
                continue
            if all(any((i + dx * r, j + dy * r) in petalas for r in range(1, 9))
                   for dx, dy in direcoes):
                cercados += 1
                if cercados == 5:
                    return True
    return False


def _centro(area, pontos):
    # Uma flor tem contorno claro, pétalas douradas e miolo escuro. Uma
    # seta da pista ou um reflexo amarelo isolado não basta.
    xs, ys = zip(*pontos)
    x0, x1, y0, y1 = min(xs), max(xs), min(ys), max(ys)
    if x0 == 0 or y0 == 0 or x1 == area.width - 1 or y1 == area.height - 1:
        return None
    w, h = x1 - x0 + 1, y1 - y0 + 1
    if not (16 <= w <= 47 and 9 <= h <= 36 and 0.75 <= w / h <= 2.7
            and 0.24 <= len(pontos) / (w * h) <= 0.90):
        return None

    x = round(sum(xs) / len(xs))
    y = round(sum(ys) / len(ys))
    if min(x - x0, x1 - x) < 5 or min(y - y0, y1 - y) < 4:
        return None
    pixels = area.load()
    claros = dourados = 0
    lados = [0, 0, 0, 0]
    for i, j in pontos:
        r, g, b = pixels[i, j]
        claros += r >= 174 and g >= 148
        dourados += 88 <= r < 165 and g < 155 and b <= 62
        if abs(i - x) >= 2 and abs(j - y) >= 1:
            lados[2 * (i > x) + (j > y)] += 1
    if claros < 15 or dourados < 18 or min(lados) < 4:
        return None
    if _tem_miolo(pixels, pontos, x, y):
        return x + ENTRADA[0], y + ENTRADA[1]
    return None


def localizar_flores(imagem):
    """Devolve centros inteiros na janela, inclusive se só algumas flores estiverem visíveis."""
    if imagem is None or imagem.size != (1366, 705) or imagem.mode != "RGB":
        return []
    area = imagem.crop(ENTRADA)
    centros = (_centro(area, pontos) for pontos in _componentes(_petalas(area)))
    return sorted(c for c in centros if c is not None)


def _cinco_distintas(centros):
    if not isinstance(centros, (tuple, list)) or len(centros) != 5:
        return False
    for p in centros:
        if (not isinstance(p, (tuple, list)) or len(p) != 2
                or any(type(v) is not int for v in p)
                or not (ENTRADA[0] <= p[0] < ENTRADA[2] and ENTRADA[1] <= p[1] < ENTRADA[3])):
            return False
    return all(dist(a, b) >= SEPARACAO for a, b in combinations(centros, 2))


def mesma_formacao(centros_antes, centros_depois):
    """A separação mínima excede duas vezes a tolerância, logo cada par é único."""
    return (_cinco_distintas(centros_antes) and _cinco_distintas(centros_depois)
            and all(any(dist(a, b) <= TOLERANCIA for b in centros_depois) for a in centros_antes))


def terreno_livre(q):
    return (bool(q.get("notas")) and not terminou(q) and not viu(q, "nivel")
            and not viu(q, "selecao") and not viu(q, "plantio")
            and not ha_painel(q))


def confirmar_formacao(fotos):
    """Exige duas fotos independentes. Não soma contagens nem preenche oclusões."""
    anterior = ultimo_indice = None
    for i, q in enumerate(fotos):
        q["cinco_entrada"] = None
        q["base_formacao"] = None
        if not terreno_livre(q) or not _cinco_distintas(q.get("centros")):
            anterior = None
            continue
        compativel = (anterior is not None and continua(anterior, q)
                      and mesma_formacao(anterior["centros"], q["centros"]))
        if q.get("repetida"):
            # Uma cópia pode manter uma leitura já confirmada por um curto
            # intervalo, sem renovar o prazo a partir de outra cópia.
            if compativel:
                q["cinco_entrada"] = anterior["cinco_entrada"]
                q["base_formacao"] = anterior["base_formacao"]
            else:
                anterior = None
            continue
        if compativel:
            q["cinco_entrada"] = True
            q["base_formacao"] = ultimo_indice
        anterior = q
        ultimo_indice = i
