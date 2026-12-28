"""Contrato de gravação com documentos sintéticos. Sem arquivos do jogador."""

import base64
import hashlib
from pathlib import Path
import unittest
from unittest.mock import patch

from gravacao import ler


def _vinculo():
    # Valores explícitos das duas ações abaixo, pela ordem de MacroFrameTiming.Bind.
    # Como BinaryWriter, cada inteiro ocupa quatro bytes, inclusive o X negativo.
    clique = (0, 0, 0, -35, 90, 0, 0, 0, 0, 220)
    tecla = (0, 84, 20, 0, 0, 0, 0, 0, 0, 1800)
    dados = b"".join(v.to_bytes(4, "little", signed=True) for v in clique + tecla)
    return base64.b64encode(hashlib.sha256(dados).digest()).decode("ascii")


class GravacaoTest(unittest.TestCase):
    def setUp(self):
        codigo = "20260421-140000-abcd"
        self.macro = dict(Target="desktop", CoordinateMode="client", Kind="steps",
                          AppProcess="Exemplo", FrameRecordingId=codigo,
                          WindowLeft=-100, WindowTop=60, WindowWidth=120, WindowHeight=90,
                          Steps=[dict(Kind=0, X=-35, Y=90, Button="left", DelayAfterMs=220),
                                 dict(Kind=0, KeyVk=84, KeyScan=20, KeyName="ignorar", DelayAfterMs=1800)])
        self.indice = dict(Id=codigo, Version=1, Ended="2026-04-21 14:00:04", Purpose="macro-reference",
                           WhoPlays="person", Target="desktop", AppProcess="exemplo",
                           ReferenceWidth=120, ReferenceHeight=90, Photos=3,
                           ActionTiming=dict(Starts=[120, 150], Ends=[230, 210],
                                             StopMs=3950, StepsId=_vinculo()))
        self._fotos((1, 1, 2, 3))

    def _fotos(self, numeros, tempos=(0, 1000, 1700, 2450)):
        self.indice["Shots"] = [dict(T=t, F=f, W=120, H=90) for t, f in zip(tempos, numeros)]

    def _ler(self, redirecionado=None):
        caminho = Path.cwd() / "Macros" / "sintetico.json"
        arquivos = [(self.macro, "macro"), (self.indice, "indice")]
        with patch.object(Path, "resolve", autospec=True, side_effect=lambda p, strict=False: p), \
                patch.object(Path, "is_symlink", autospec=True, side_effect=lambda p: p.name == redirecionado), \
                patch("gravacao.ler_json", side_effect=arquivos):
            return ler(caminho)

    def test_foto_reutilizada_preserva_cada_instante(self):
        dados = self._ler()
        self.assertEqual([(f["n"], f["arquivo"], f["t"]) for f in dados["fotos"]],
                         [(1, 1, 0), (2, 1, 1000), (3, 2, 1700), (4, 3, 2450)])
        self.assertEqual(dados["fotos"][0]["caminho"], dados["fotos"][1]["caminho"])
        self.assertEqual(dados["fotos"][3]["caminho"].name, "f000003.jpg")

    def test_ordem_dos_arquivos_mesmo_quando_todos_os_numeros_estao_presentes(self):
        for numeros in ((2, 1, 2, 3), (1, 2, 1, 3), (1, 3, 2, 3), (1, 2, 2, 2), (True, 1, 2, 3)):
            with self.subTest(numeros=numeros), self.assertRaises(ValueError):
                self._fotos(numeros)
                self._ler()

    def test_marcador_de_interrupcao_inclusive_em_jpeg_reutilizado(self):
        self.assertFalse(any(f["quebra"] for f in self._ler()["fotos"]))
        self.indice["Shots"][1]["BreakBefore"] = True
        dados = self._ler()
        self.assertEqual([f["quebra"] for f in dados["fotos"]], [False, True, False, False])
        self.assertEqual(dados["lacunas"], 1)
        self.assertTrue(dados["relogio"]["originais"])
        self._fotos((1, 1, 2, 3), (0, 1700, 1800, 2450))
        self.indice["Shots"][1]["BreakBefore"] = True
        self.assertEqual(self._ler()["lacunas"], 1)
        for invalido in (None, 0, 1, "false"):
            with self.subTest(valor=invalido), self.assertRaises(ValueError):
                self.indice["Shots"][1]["BreakBefore"] = invalido
                self._ler()

    def test_instantes_estritamente_crescentes_mesmo_se_a_foto_for_a_mesma(self):
        for segundo in (500, 499):
            with self.subTest(segundo=segundo), self.assertRaises(ValueError):
                self._fotos((1, 1, 2, 3), (500, segundo, 1700, 2450))
                self._ler()

    def test_indice_precisa_pertencer_ao_macro_e_estar_completo(self):
        original = self.indice.copy()
        for alteracao in (dict(Id="20260421-140001-abcd"), dict(AppProcess="outro"), dict(Ended=True),
                          dict(Ended="2026-02-31 05:10:00"), dict(Version=True),
                          dict(Purpose="flow"), dict(WhoPlays="macro"), dict(ReferenceWidth=121)):
            with self.subTest(alteracao=alteracao), self.assertRaises(ValueError):
                self.indice = {**original, **alteracao}
                self._ler()

    def test_uma_acao_incompativel_nao_vira_clique_simples(self):
        original = self.macro["Steps"][0]
        for alteracao in (dict(Kind=False), dict(IsRight=True), dict(Button="right"), dict(X=-101)):
            with self.subTest(alteracao=alteracao), self.assertRaises(ValueError):
                self.macro["Steps"][0] = {**original, **alteracao}
                self._ler()

    def test_indice_e_jpeg_redirecionados_sao_recusados(self):
        for nome in ("index.json", "f000002.jpg"):
            with self.subTest(nome=nome), self.assertRaises(ValueError):
                self._ler(redirecionado=nome)

    def test_tempos_originais_sobrepostos_e_espera_apos_a_ultima_soltura(self):
        dados = self._ler()
        self.assertTrue(dados["relogio"]["originais"])
        self.assertFalse(dados["relogio"]["incerto"])
        self.assertEqual(dados["relogio"]["fim"], 3950)
        clique, tecla = dados["acoes"]
        self.assertEqual((clique["x"], clique["y"]), (65, 30))
        self.assertEqual(tecla["tecla"], "T")
        self.assertEqual([(a["t"], a["duracao"], a["pausa"]) for a in dados["acoes"]],
                         [(120, 110, 0), (150, 60, 3720)])

    def test_lacuna_final_exige_parada_validada_e_mais_de_1500_ms(self):
        for parada, esperado in ((2450, 0), (3950, 0), (3951, 1)):
            with self.subTest(parada=parada):
                self.indice["ActionTiming"]["StopMs"] = parada
                self.assertEqual(self._ler()["lacunas"], esperado)

    def test_lacunas_inicial_intermediaria_e_final_somam(self):
        self._fotos((1, 1, 2, 3), (1501, 3001, 4502, 5000))
        self.indice["ActionTiming"]["StopMs"] = 6501
        self.assertEqual(self._ler()["lacunas"], 3)

    def test_edicao_de_clique_invalida_o_relogio_mas_preserva_as_pausas(self):
        self.macro["Steps"][0]["X"] += 1
        self.indice["ActionTiming"]["StopMs"] = 9999
        dados = self._ler()
        self.assertFalse(dados["relogio"].get("originais"))
        self.assertTrue(dados["relogio"]["incerto"])
        self.assertEqual(dados["lacunas"], 0)
        self.assertEqual([a["pausa"] for a in dados["acoes"]], [220, 1800])

    def test_horarios_invalidos_nao_sao_aplicados_parcialmente(self):
        original = self.indice["ActionTiming"]
        for alteracao in (dict(Starts=[120]), dict(Ends=[230]), dict(Starts=[120, 119]),
                          dict(Ends=[230, 149]), dict(Ends=[230, 3951]), dict(Starts=[False, 150]),
                          dict(StopMs=2449), dict(StopMs=1200001), dict(StepsId="outro")):
            with self.subTest(alteracao=alteracao):
                self.indice["ActionTiming"] = {**original, **alteracao}
                dados = self._ler()
                self.assertFalse(dados["relogio"].get("originais"))
                self.assertTrue(dados["relogio"]["incerto"])
                self.assertEqual([a["t"] for a in dados["acoes"]], [0, 220])
                self.assertEqual(dados["lacunas"], 0)

    def test_gravacao_antiga_sem_relogio_mantem_a_espera_ate_apos_a_foto_final(self):
        del self.indice["ActionTiming"]
        self.macro["Steps"][1]["DelayAfterMs"] = 60000
        dados = self._ler()
        self.assertFalse(dados["relogio"].get("originais"))
        self.assertEqual(dados["acoes"][-1]["pausa"], 60000)
        self.assertEqual(dados["relogio"]["fim"], 60270)
        self.assertEqual(dados["lacunas"], 0)
