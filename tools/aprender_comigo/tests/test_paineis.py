"""Leitura conservadora, com notas sintéticas e sem fotos do jogador."""

import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch

from paineis import LeitorPaineis, _estado_maximo
from visao import _escolher


def nota(valor):
    return Mock(return_value=valor)


class PaineisTest(unittest.TestCase):
    def setUp(self):
        self.cena = SimpleNamespace(mode="RGB", size=(1366, 705))
        self.leitor = object.__new__(LeitorPaineis)
        self.leitor.fechar = nota(100)
        self.leitor.lista = Mock()
        self.leitor.retratos = {"bronze": nota(99), "star": nota(45)}

    def test_foto_ausente_ou_incompativel_nao_equivale_a_desligado(self):
        for imagem in (None, SimpleNamespace(size=(1366, 728)),
                       SimpleNamespace(mode="L", size=(1366, 705))):
            self.assertTrue(all(v is None for v in self.leitor.ler(imagem).values()))
        self.leitor.fechar.assert_not_called()
        with self.assertRaises(ValueError):
            LeitorPaineis([], [], [])

    def test_recusa_retrato_ambiguo_e_botoes_sem_contraste(self):
        self.leitor.retratos["star"] = nota(90)
        leitura = self.leitor.ler(self.cena)
        self.assertIsNone(leitura["unidade"])
        self.assertIs(leitura["painel_aberto"], True)
        self.assertIsNone(_escolher({False: 85, True: 40}))
        self.assertIsNone(_escolher({True: 94, False: 94}))
        self.assertIs(_escolher({True: 34, False: 99}), False)

    def test_cinco_oferecido_nao_e_o_nivel_atual(self):
        self.assertIs(_estado_maximo(4, False, False, False), False)
        self.assertIsNone(_estado_maximo(4, True, False, False))
        self.assertIsNone(_estado_maximo(None, True, True, True))
        self.assertIsNone(_estado_maximo(5, True, True, False))
        self.assertIsNone(_estado_maximo(5, True, False, True))
        self.assertIsNone(_estado_maximo(5, False, True, True))
        self.assertIs(_estado_maximo(5, True, True, True), True)

    def test_auto_individual_so_existe_enquanto_a_bronze_pode_evoluir(self):
        l = self.leitor
        l.niveis = {4: nota(99), 5: nota(33)}
        l.nome_cinco = l.fim_colunas = l.fim_botoes = nota(10)
        l.individual = {True: nota(96), False: nota(30)}
        self.assertIs(l.ler(self.cena)["auto_bronze"], True)
        l.niveis = {4: nota(25), 5: nota(97)}
        l.nome_cinco = l.fim_colunas = l.fim_botoes = nota(98)
        self.assertIsNone(l.ler(self.cena)["auto_bronze"])
        l.retratos["bronze"] = nota(15)
        l.retratos["star"] = nota(99)
        self.assertIsNone(l.ler(self.cena)["bronze_max"])

    @patch("paineis.localizar_flores", return_value=[])
    def test_linhas_e_painel_individual_nao_se_sobrepoem(self, flores):
        l = self.leitor
        l.retratos["star"] = nota(100)
        self.assertIsNone(l.ler(self.cena)["centros"])
        flores.assert_not_called()
        l.lista.ler.assert_not_called()
        l.fechar = nota(0)
        linhas = [dict(estrela=True, nivel=5), dict(estrela=True, nivel=None)]
        l.lista.ler.return_value = dict(auto_geral=None, total=5, linhas=linhas)
        dados = l.ler(self.cena)
        self.assertIs(dados["gerente"], True)
        self.assertIsNone(dados["auto_geral"])
        self.assertIsNone(dados["duas_max"])
        linhas[1].update(nivel=5)
        l.lista.ler.return_value["auto_geral"] = True
        dados = l.ler(self.cena)
        self.assertIs(dados["auto_geral"], True)
        self.assertIs(dados["duas_max"], True)
        self.assertIsNone(dados["cinco_entrada"])
        linhas[1].update(estrela=None)
        self.assertIsNone(l.ler(self.cena)["duas_max"])
