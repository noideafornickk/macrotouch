"""Geometria e identificação de linhas com imagens sintéticas do Manager."""

import unittest
from unittest.mock import patch

from PIL import Image

from gerente import LeitorLista


def painel(centros, barra, niveis, auto=True, altura=145):
    """Formas distinguíveis dentro dos recortes, sem fotos de jogadores."""
    imagem = Image.new("RGB", (1366, 705), "#888888")
    imagem.paste("red", (935, 165, 958, 211))
    imagem.paste("green", (1058, 553, 1118, 585))
    imagem.paste("white" if auto else "black", (1012, 553, 1026, 584))
    if barra is not None:
        imagem.paste("white", (1335, barra, 1342, barra + altura))
    for y, nivel in zip(centros, niveis, strict=True):
        imagem.paste("black", (1015, y - 79, 1107, y + 11))
        imagem.paste("white", (1020, y - 76, 1053, y - 54))
        imagem.paste("yellow", (1022, y - 48, 1080, y - 21))
        x = 1089 + (nivel - 1) * 2
        imagem.paste("white", (x, y - 8, x + 2, y + 8))
        imagem.paste("yellow" if nivel == 5 else "green", (1117, y - 51, 1142, y - 11))
    return imagem


def ensino(numero):
    niveis = {74: (1, 1), 76: (3, 2), 81: (3, 3), 116: (4, 4), 130: (5, 5)}
    return painel((293, 457), 176, niveis[numero], auto=numero != 74)


class GerenteTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with patch("visao._abrir", side_effect=ensino):
            cls.leitor = LeitorLista(list(range(1, 131)))

    def test_topo_meio_e_fim_preservam_o_indice_ao_rever_a_quarta_planta(self):
        for barra, centros, indices in (
            (176, (293, 457), [1, 2]), (302, (324, 488), [3, 4]),
            (383, (299, 463), [4, 5]), (248, (287, 451), [2, 3]),
        ):
            with self.subTest(barra=barra):
                dados = self.leitor.ler(painel(centros, barra, (5, 5)))
                self.assertEqual(dados["total"], 5)
                self.assertIs(dados["auto_geral"], True)
                self.assertEqual(dados["linhas"], [
                    dict(y=y, indice=i, nivel=5, estrela=True) for y, i in zip(centros, indices)
                ])

    def test_cada_nivel_e_lido_na_sua_linha_sem_pressupor_o_maximo(self):
        for niveis in ((1, 2), (2, 3), (4, 5)):
            dados = self.leitor.ler(painel((324, 488), 302, niveis, auto=False))
            self.assertIs(dados["auto_geral"], False)
            self.assertEqual([l["nivel"] for l in dados["linhas"]], list(niveis))

    def test_sem_barra_unica_e_compativel_o_auto_e_os_niveis_ficam_sem_indices(self):
        for topo, altura in ((None, 145), (176, 101), (302, 145), (174, 145)):
            with self.subTest(topo=topo):
                dados = self.leitor.ler(painel((293, 457), topo, (5, 5), altura=altura))
                self.assertIs(dados["auto_geral"], True)
                self.assertIsNone(dados["total"])
                self.assertEqual([l["indice"] for l in dados["linhas"]], [None, None])
                self.assertEqual([l["nivel"] for l in dados["linhas"]], [5, 5])
        imagem = ensino(130)
        imagem.paste("white", (1335, 390, 1342, 400))
        self.assertIsNone(self.leitor.ler(imagem)["total"])

    def test_linha_cortada_nao_se_confunde_com_a_vizinha(self):
        imagem = painel((160, 324, 488), 302, (1, 5, 5))
        imagem.paste("white", (1015, 434, 1107, 440))
        self.assertEqual(self.leitor.ler(imagem)["linhas"],
                         [dict(y=324, indice=3, nivel=5, estrela=True)])

    def test_troca_de_retrato_ou_nome_invalida_apenas_a_unidade_afetada(self):
        for caixa in ((1019, 216, 1099, 242), (1020, 243, 1100, 278)):
            imagem = ensino(130)
            imagem.paste("blue", caixa)
            a, b = self.leitor.ler(imagem)["linhas"]
            self.assertIsNone(a["estrela"])
            self.assertIsNone(a["nivel"])
            self.assertEqual(b["nivel"], 5)

    def test_cadeado_e_numero_devem_concordar(self):
        imagem = ensino(130)
        imagem.paste("green", (1117, 242, 1142, 282))
        imagem.paste("black", (1089, 449, 1102, 465))
        dados = self.leitor.ler(imagem)
        self.assertEqual([l["nivel"] for l in dados["linhas"]], [None, None])
        self.assertTrue(all(l["estrela"] for l in dados["linhas"]))

    def test_painel_incompleto_e_imagem_incompativel(self):
        for imagem in (None, Image.new("RGB", (512, 512)), Image.new("L", (1366, 705))):
            self.assertIsNone(self.leitor.ler(imagem))
        for caixa in ((934, 162, 982, 212), (1056, 552, 1181, 587)):
            imagem = ensino(130)
            imagem.paste("black", caixa)
            self.assertIsNone(self.leitor.ler(imagem))
        imagem = ensino(130)
        imagem.paste("black", (1010, 552, 1041, 584))
        self.assertIsNone(self.leitor.ler(imagem)["auto_geral"])
