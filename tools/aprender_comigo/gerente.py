"""Linhas de Star Fruit no Manager. Os índices são posições na lista desta foto."""

from itertools import groupby

from visao import _escolher, _modelo


# Perfil de 1366 × 705. A parte rolável termina antes do rodapé fixo.
_TOPO, _FIM = 169, 537
_PRIMEIRO, _PASSO = 293, 164  # centros do nível, em pixels
_BARRA_INICIO, _BARRA_FIM = 176, 383  # topo do cursor da lista de cinco
_CURSO = 3 * _PASSO - 6  # no fim, o quarto nível fica 6 px abaixo do primeiro no início


def _trechos(coluna, claro):
    for ativo, grupo in groupby(range(_TOPO, _FIM), key=lambda y: claro(coluna[y - _TOPO])):
        if ativo:
            pontos = list(grupo)
            yield pontos[0], len(pontos)


def _posicoes(imagem):
    """Recupera só retratos inteiros pelas duas bordas verticais de 90 px."""
    def coluna(x):
        return imagem.crop((x, _TOPO, x + 1, _FIM)).convert("L").tobytes()

    def alturas(x):
        return {y + 79 for y, h in _trechos(coluna(x), lambda v: v < 85)
                if h == 90 and y > _TOPO and y + h < _FIM}

    centros = sorted(alturas(1016) & alturas(1105))
    if not centros or any(b - a != _PASSO for a, b in zip(centros, centros[1:])):
        return None, []

    # Um cursor mais curto pode representar várias quantidades de unidades.
    # Só indexamos o tamanho observado para cinco. As posições visíveis
    # continuam úteis mesmo sem um índice absoluto confiável.
    sem_indice = [(y, None) for y in centros]
    lados = [list(_trechos(coluna(x), lambda v: v > 180)) for x in (1336, 1340)]
    if len(lados[0]) != 1 or lados[0] != lados[1]:
        return None, sem_indice
    topo, altura = lados[0][0]
    if altura != 145 or not _BARRA_INICIO <= topo <= _BARRA_FIM:
        return None, sem_indice
    fracao = (topo - _BARRA_INICIO) / (_BARRA_FIM - _BARRA_INICIO)
    primeiro = _PRIMEIRO - fracao * _CURSO
    posicoes = []
    for y in centros:
        i = round((y - primeiro) / _PASSO)
        # Pequena tolerância à quantização em pixels do cursor da barra.
        if not 0 <= i < 5 or abs(y - (primeiro + i * _PASSO)) > 4:
            return None, sem_indice
        posicoes.append((y, i + 1))
    return 5, posicoes


class LeitorLista:
    def __init__(self, fotos):
        # O título do Manager desaparece quando a lista rola.
        self.fechar = _modelo(fotos, 74, (934, 162, 982, 212))
        self.rodape = _modelo(fotos, 74, (1056, 552, 1181, 587))
        self.geral = {ligado: _modelo(fotos, n, (1010, 552, 1041, 584))
                      for ligado, n in [(False, 74), (True, 130)]}
        self.nome = _modelo(fotos, 130, (1019, 216, 1099, 242))
        self.retrato = _modelo(fotos, 130, (1020, 243, 1100, 278))
        self.cadeado = _modelo(fotos, 130, (1116, 242, 1169, 282))
        self.setas = [_modelo(fotos, n, (1116, 242, 1169, 282)) for n in (74, 116)]

        # Na foto 76 o segundo cartão está no nível 2 e o primeiro já no 3.
        self.niveis = {}
        for nivel, n in enumerate((74, 76, 81, 116, 130), start=1):
            y = _PRIMEIRO + (_PASSO if nivel == 2 else 0)
            self.niveis[nivel] = (_modelo(fotos, n, (1089, y - 8, 1102, y + 8)), y)

    def _linha(self, imagem, y, indice):
        linha = dict(y=y, indice=indice, estrela=None, nivel=None)
        dy = y - _PRIMEIRO
        if self.nome(imagem, dy) < 90 or self.retrato(imagem, dy) < 90:
            return linha
        linha["estrela"] = True
        nivel = _escolher({n: modelo(imagem, y - base)
                           for n, (modelo, base) in self.niveis.items()})
        fim = _escolher({True: self.cadeado(imagem, dy),
                         False: max(seta(imagem, dy) for seta in self.setas)})
        # A última melhoria substitui as setas por um cadeado. Exigir
        # concordância para não promover um dígito duvidoso ao máximo.
        if nivel is not None and fim is not None and (nivel == 5) == fim:
            linha["nivel"] = nivel
        return linha

    def ler(self, imagem):
        if (imagem is None or imagem.size != (1366, 705) or imagem.mode != "RGB"
                or self.rodape(imagem) < 90 or self.fechar(imagem) < 90):
            return None
        auto = _escolher({k: m(imagem) for k, m in self.geral.items()})
        total, posicoes = _posicoes(imagem)
        return dict(total=total, auto_geral=auto,
                    linhas=[self._linha(imagem, y, indice) for y, indice in posicoes])
