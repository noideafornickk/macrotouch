"""Correspondência de recortes da janela em escala de 0 a 100."""

import hashlib
from io import BytesIO
from math import sqrt

from PIL import Image, ImageChops, ImageStat


def ler_jpeg(foto):
    caminho = foto["caminho"]
    try:
        if not caminho.is_file() or caminho.is_symlink() or caminho.resolve().parent != caminho.parent:
            return None
        with caminho.open("rb") as entrada:
            dados = entrada.read((4 << 20) + 1)
        return dados if len(dados) <= 4 << 20 else None
    except OSError:
        return None


def jpeg_conferido(foto):
    """Uma releitura para medir ou exibir só vale se ainda for a mesma foto."""
    dados = ler_jpeg(foto)
    if dados and hashlib.sha256(dados).digest() == foto.get("assinatura"):
        return dados
    return None


def _abrir(foto, conteudo=None):
    try:
        dados = ler_jpeg(foto) if conteudo is None else conteudo
        if not dados:
            return None
        with Image.open(BytesIO(dados), formats=["JPEG"]) as imagem:
            if imagem.size == (foto["largura"], foto["altura"]):
                return imagem.convert("RGB")
    except (OSError, ValueError, Image.DecompressionBombError):
        pass
    return None


def _limites(caixa):
    x, y, w, h = caixa
    return x, y, x + w, y + h


def _detalhe(recorte):
    # Pixels.Gray e ImageFind.Detail em abb55f4, inclusive a divisão inteira.
    canais = iter(recorte.tobytes())
    soma = quadrados = 0
    for r, g, b in zip(canais, canais, canais):
        cinza = (30 * r + 59 * g + 11 * b) // 100
        soma += cinza
        quadrados += cinza * cinza
    n = recorte.width * recorte.height
    return sqrt(max(0, quadrados / n - (soma / n) ** 2))


def _momentos(imagem):
    dados = ImageStat.Stat(imagem)
    return sum(dados.sum), sum(dados.sum2)


def _nota(modelo, momentos, amostra):
    """ColorNcc e ToScore na mesma posição. Uma média para os canais juntos."""
    n = 3 * modelo.width * modelo.height
    sa, qa = momentos
    sb, qb = _momentos(amostra)
    va, vb = n * qa - sa * sa, n * qb - sb * sb
    if va <= n * 1e-9 or vb <= n * 1e-9:
        return 0
    # 2ab = a² + b² - |a-b|². O histograma evita percorrer os pixels em Python.
    distancia = sum(ImageStat.Stat(ImageChops.difference(modelo, amostra)).sum2)
    produto = n * ((qa + qb - distancia) // 2) - sa * sb
    return round(100 * min(1.0, max(0.0, produto / sqrt(va * vb))))


def _modelo(fotos, numero, limites):
    if not 1 <= numero <= len(fotos):
        raise ValueError(f"Falta a foto de referência {numero}.")
    foto = _abrir(fotos[numero - 1])
    if foto is None or foto.size != (1366, 705):
        raise ValueError(f"Foto de referência {numero} indisponível ou incompatível.")
    with foto:
        trecho = foto.crop(limites)
    if _detalhe(trecho) < 6:
        raise ValueError(f"Recorte de referência sem detalhe na foto {numero}.")
    momentos = _momentos(trecho)
    x1, y1, x2, y2 = limites

    def nota(imagem, dy=0):
        if y1 + dy < 0 or y2 + dy > imagem.height:
            return 0
        return _nota(trecho, momentos, imagem.crop((x1, y1 + dy, x2, y2 + dy)))

    return nota


def _escolher(notas):
    """Conservar o desconhecido quando falta evidência ou há empate próximo."""
    melhor, seguinte = sorted(notas, key=notas.get, reverse=True)[:2]
    if notas[melhor] >= 90 and notas[melhor] - notas[seguinte] >= 10:
        return melhor
    return None


# Perfil da demonstração. Os números identificam somente as fontes de calibração.
REFERENCIAS = {
    "derrota": (10, [484, 473, 149, 32]),
    "vitoria": (314, [484, 490, 149, 32]),
    "nivel": (13, [881, 350, 94, 68]),
    "desligado": (17, [719, 46, 36, 34]),
    "ligado": (24, [719, 46, 36, 34]),
    "chegada": (24, [427, 254, 258, 57]),
    "selecao": (28, [41, 193, 120, 33]),
    # Controles de recolher e informações da ficha, comuns a outros plantios.
    "plantio": (28, [178, 79, 42, 84]),
    "zero": (28, [610, 514, 13, 16]),
    "uma": (33, [610, 514, 13, 16]),
    "ficha": (27, [73, 410, 52, 26]),
    "vermelho": (28, [405, 675, 47, 21]),
    "verde": (33, [405, 675, 47, 21]),
    "colocada": (31, [482, 521, 148, 27]),
    "alvo": (133, [792, 356, 135, 37]),
    "resultado": (308, [616, 231, 138, 44]),
}


class LeitorSinais:
    def __init__(self, ensino):
        self.modelos = {chave: _modelo(ensino, n, _limites(caixa))
                        for chave, (n, caixa) in REFERENCIAS.items()}

    def ler(self, imagem):
        return {chave: nota(imagem) for chave, nota in self.modelos.items()}
