"""Sinais de painéis e da defesa no perfil de 1366 × 705.

As amostras abaixo ensinam os recortes. A leitura de uma cena independe de
qual partida está sendo lida, do relógio e das ações gravadas.
"""

from formacao import localizar_flores
from gerente import LeitorLista
from visao import _escolher, _modelo


_RETRATOS = {"star": 31, "soul": 55, "bronze": 70, "witch": 114,
             "trans": 122, "grim": 139, "clover": 141}
_NIVEIS_BRONZE = {1: 47, 2: 57, 3: 81, 4: 101, 5: 126}


def _estado_maximo(nivel, nome_cinco, fim_colunas, fim_botoes):
    # O 5 verde à direita é uma oferta, não o nível que a Bronze já tem.
    if nivel == 5 and nome_cinco and fim_colunas and fim_botoes:
        return True
    if nivel in (1, 2, 3, 4) and not (nome_cinco or fim_colunas or fim_botoes):
        return False
    return None


class LeitorPaineis:
    def __init__(self, ensino, segunda, terceira):
        self.fechar = _modelo(ensino, 31, (947, 337, 988, 377))
        self.retratos = {nome: _modelo(ensino, n, (455, 365, 646, 514))
                         for nome, n in _RETRATOS.items()}
        self.niveis = {nivel: _modelo(segunda, n, (817, 422, 841, 447))
                       for nivel, n in _NIVEIS_BRONZE.items()}
        self.nome_cinco = _modelo(segunda, 126, (625, 522, 651, 549))
        self.fim_colunas = _modelo(segunda, 126, (862, 416, 930, 550))
        self.fim_botoes = _modelo(segunda, 126, (757, 566, 904, 610))
        self.individual = {ligado: _modelo(segunda, n, (690, 563, 733, 608))
                           for ligado, n in [(False, 47), (True, 48)]}

        self.lista = LeitorLista(terceira)

    def ler(self, imagem):
        dados = dict(painel_aberto=None, unidade=None, nivel_bronze=None, bronze_max=None, auto_bronze=None,
                     gerente=None, auto_geral=None, duas_max=None, cinco_entrada=None,
                     centros=None, lista=None, niveisVisiveis=None)
        if imagem is None or imagem.size != (1366, 705) or imagem.mode != "RGB":
            return dados

        dados["painel_aberto"] = self.fechar(imagem) >= 90
        if dados["painel_aberto"]:
            dados["unidade"] = _escolher({k: m(imagem) for k, m in self.retratos.items()})
        if dados["unidade"] == "bronze":
            nivel = _escolher({k: m(imagem) for k, m in self.niveis.items()})
            dados["nivel_bronze"] = nivel
            dados["bronze_max"] = _estado_maximo(nivel, self.nome_cinco(imagem) >= 90,
                                                 self.fim_colunas(imagem) >= 90,
                                                 self.fim_botoes(imagem) >= 90)
            if dados["bronze_max"] is False:
                dados["auto_bronze"] = _escolher({k: m(imagem) for k, m in self.individual.items()})

        if dados["painel_aberto"]:
            return dados

        dados["centros"] = localizar_flores(imagem)
        lista = self.lista.ler(imagem)
        if lista is not None:
            dados.update(gerente=True, auto_geral=lista["auto_geral"], lista=lista)
            linhas = lista["linhas"]
            if linhas and all(item["nivel"] is not None for item in linhas):
                dados["niveisVisiveis"] = [item["nivel"] for item in linhas]
                if len(linhas) == 2 and all(item["estrela"] is True for item in linhas):
                    dados["duas_max"] = dados["niveisVisiveis"] == [5, 5]
        return dados
