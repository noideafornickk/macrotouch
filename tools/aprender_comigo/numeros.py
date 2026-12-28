"""Leitura visual conservadora do HUD da demonstração. Só usa fotos locais."""

import re

from PIL import Image, ImageChops

from visao import _abrir


# Anotações da gravação de referência. Os índices só localizam modelos de
# calibração. A classificação de uma imagem nunca recebe índice ou tempo.
_ONDAS = (28, 34, 43, 49, 56, 62, 72, 77, 84, 91, 99, 107, 115, 120, 130, 137, 145,
          152, 158, 163, 172, 180, 190, 198, 204, 212, 220, 229, 238, 245, 253, 261, 267, 277, 295)
_SALDOS = {
    28: (595, "400"), 31: (306, "108"), 56: (306, "2,732"), 72: (306, "2,286"),
    107: (595, "23,866"), 108: (595, "434"), 147: (595, "65,509"), 152: (69, "562"),
    163: (595, "5,707"), 220: (595, "3,121"), 267: (595, "415,191"),
}
_TAMANHO = (1366, 705)


def _bits(imagem, corte=125):
    mascara = imagem.convert("L").point(lambda x: 255 if x >= corte else 0)
    return int.from_bytes(mascara.convert("1").tobytes(), "big")


def _glifo(imagem):
    caixa = imagem.getbbox()
    if not caixa:
        return 0
    return _bits(imagem.crop(caixa).resize((16, 24), Image.Resampling.BILINEAR))


def _proximo(alvo, modelos, limite, margem):
    """Só aceita vizinho único. Exemplos da mesma classe não competem."""
    melhores = {}
    for nome, modelo in modelos:
        erro = (alvo ^ modelo).bit_count()
        if nome not in melhores or erro < melhores[nome]:
            melhores[nome] = erro
    ordem = sorted((erro, nome) for nome, erro in melhores.items())
    if len(ordem) >= 2 and ordem[0][0] <= limite and ordem[1][0] - ordem[0][0] >= margem:
        return ordem[0][1]
    return None


def _onda(imagem):
    # Dígitos cinza. O aviso branco entre ondas foge desse padrão.
    r, g, b = imagem.crop((724, 16, 754, 35)).split()
    minimo = ImageChops.darker(r, ImageChops.darker(g, b))
    maximo = ImageChops.lighter(r, ImageChops.lighter(g, b))
    cinzas = ImageChops.subtract(maximo, minimo).point(lambda x: 255 if x < 18 else 0)
    return _bits(ImageChops.multiply(cinzas, minimo.point(lambda x: 255 if x > 26 else 0)))


def _partes(imagem, y):
    # Isola o verde do saldo e separa componentes por colunas vazias.
    r, g, b = imagem.crop((340, y - 20, 700, y + 20)).split()
    verde = ImageChops.multiply(
        ImageChops.subtract(g, r).point(lambda x: 255 if 20 <= x <= 145 else 0),
        ImageChops.subtract(g, b).point(lambda x: 255 if x >= 98 else 0),
    )
    # No gramado iluminado o verde pode passar de 150. O tom amarelado da
    # carteira e dos algarismos também tem vermelho, mesmo após compressão.
    verde = ImageChops.multiply(verde, r.point(lambda x: 255 if x >= 55 else 0))
    faixa = ImageChops.multiply(verde, g.point(lambda x: 255 if x >= 150 else 0))
    inicio = None
    for x, ativo in enumerate(faixa.getprojection()[0] + [0]):
        if ativo and inicio is None:
            inicio = x
        if not ativo and inicio is not None:
            if x - inicio >= 4:
                parte = faixa.crop((inicio, 0, x, faixa.height))
                caixa = parte.getbbox()
                yield inicio + 340, caixa[1], parte.crop(caixa)
            inicio = None


def _linha(imagem, y):
    partes = list(_partes(imagem, y))
    for i, (x, topo, icone) in enumerate(partes):
        if not (400 <= x <= 560 and 42 <= icone.width <= 47 and
                4 <= topo <= 10 and 23 <= icone.height <= 30):
            continue
        anterior = x + icone.width
        itens = []
        for pos, alto, item in partes[i + 1:]:
            minimo, maximo = (3, 12) if itens else (15, 24)
            if not minimo <= pos - anterior <= maximo:
                break
            if 10 <= item.width <= 22 and 4 <= alto <= 10 and 24 <= item.height <= 30:
                itens.append(_glifo(item))
            elif 33 <= item.width <= 35 and 4 <= alto <= 10 and 24 <= item.height <= 30:
                # Alguns pares têm projeções sobrepostas (por exemplo, 74).
                # Cada metade deve passar pela mesma validação de confiança.
                meio = item.width // 2
                itens.extend((_glifo(item.crop((0, 0, meio, item.height))),
                              _glifo(item.crop((meio, 0, item.width, item.height)))))
            elif 4 <= item.width <= 9 and 27 <= alto <= 32 and 6 <= item.height <= 12:
                itens.append(",")
            else:
                break
            anterior = pos + item.width
        else:
            if itens and 590 <= anterior <= 690:
                return _glifo(icone), itens
    return None


def _valor(texto):
    if re.fullmatch(r"0|[1-9][0-9]{0,2}(?:,[0-9]{3}){0,2}", texto):
        return int(texto.replace(",", ""))
    return None


def _rotulo(imagem):
    return _bits(imagem.crop((710, 419, 785, 446)), 155)


class LeitorNumeros:
    def __init__(self, referencia):
        self.ondas, self.digitos, self.icones = [], [], []
        self.rotulos = []
        for foto in referencia:
            n = foto["n"]
            if n not in _ONDAS and n not in _SALDOS and n != 114:
                continue
            imagem = _abrir(foto)
            if imagem is None:
                continue
            if imagem.size != _TAMANHO:
                imagem.close()
                continue
            if n in _ONDAS:
                amostra = _onda(imagem)
                if 50 <= amostra.bit_count() <= 260:
                    self.ondas.append((_ONDAS.index(n) + 1, amostra))
            if n in _SALDOS:
                y, texto = _SALDOS[n]
                linha = _linha(imagem, y)
                if linha and len(linha[1]) == len(texto) and all(
                    (v == ",") == (c == ",") for c, v in zip(texto, linha[1])
                ):
                    self.icones.append(linha[0])
                    self.digitos.extend((c, v) for c, v in zip(texto, linha[1]) if c != ",")
            if n in (31, 114):
                rotulo = _rotulo(imagem)
                if rotulo:
                    self.rotulos.append(rotulo)
            imagem.close()
        # Uma classe ausente poderia promover o vizinho errado à primeira
        # opção. Desativa só o campo cuja calibração estiver incompleta.
        if len({k for k, _ in self.ondas}) != 35 or len({v for _, v in self.ondas}) != 35:
            self.ondas.clear()
        if len({c for c, _ in self.digitos}) != 10:
            self.digitos.clear()
        self.niveis = [(int(c), v) for c, v in self.digitos if c in "12345"]

    def _saldo(self, imagem, y):
        linha = _linha(imagem, y)
        if not linha or not any((icone ^ linha[0]).bit_count() <= 45 for icone in self.icones):
            return None
        texto = ""
        for item in linha[1]:
            c = "," if item == "," else _proximo(item, self.digitos, 48, 16)
            if c is None:
                return None
            texto += c
        return _valor(texto)

    def _nivel(self, imagem):
        rotulo = _rotulo(imagem)
        if any((modelo ^ rotulo).bit_count() <= 35 for modelo in self.rotulos):
            branco = imagem.crop((817, 419, 841, 446)).convert("L").point(lambda x: 255 if x >= 155 else 0)
            return _proximo(_glifo(branco), self.niveis, 65, 25)
        return None

    def ler(self, imagem):
        saida = dict(saldo=None, onda=None, nivel=None)
        if imagem is None or imagem.size != _TAMANHO or imagem.mode != "RGB":
            return saida
        if self.ondas:
            saida["onda"] = _proximo(_onda(imagem), self.ondas, 28, 10)
        if self.digitos:
            saldos = {y: self._saldo(imagem, y) for y in (69, 306, 595)}
            encontrados = [s for s in saldos.values() if s is not None]
            if len(encontrados) == 1:
                saida["saldo"] = encontrados[0]
            saida["nivel"] = self._nivel(imagem)
        return saida
