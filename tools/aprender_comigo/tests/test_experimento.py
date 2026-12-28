"""Transição entre rodadas e associação de plantios em imagens sintéticas."""
import copy
import json
import unittest
from unittest.mock import patch

from PIL import ImageChops

from estrategias import observar_defesa
from experimento import _plantios, _reinicio, experimentar
from formacao import confirmar_formacao
from test_deslocamento import FLORES, PONTOS, mapa
from test_percurso import cena, clique, painel


def enumerar(cenas):
    for n, q in enumerate(cenas, 1):
        q["n"] = n
    return cenas


def rodada():
    centros = FLORES + [(466, 281), (515, 290), (536, 235)]
    cenas = enumerar([cena(0, "nivel"), painel(100), cena(200, "selecao", centros=[]),
                      painel(300), cena(400, centros=centros), cena(500, centros=centros),
                      cena(600, centros=FLORES), cena(700, "resultado"),
                      cena(800, "resultado", "vitoria")])
    confirmar_formacao(cenas)
    return cenas


def volta():
    return [cena(1200, "nivel"), cena(1800, "ligado"), cena(2800, "ligado"), cena(3800, "chegada")]


class ExperimentoTest(unittest.TestCase):
    def setUp(self):
        self.cenas = rodada()
        x, y = PONTOS[0]
        self.acoes = [dict(t=150, tipo="tecla", tecla="1"), dict(clique(250), n=6, x=x, y=y)]

    def analisar(self, cenas, originais=True, ausente=None, trecho_curto=False):
        enumerar(cenas)
        sessao = dict(relogio=dict(originais=originais), fotos=cenas, acoes=self.acoes)
        defesa = observar_defesa(cenas)
        antes = copy.deepcopy((sessao, defesa))

        def abrir(foto, _):
            t = foto["t"]
            if t >= 1800:
                fundo = mapa([])
                if foto.get("oculta"):
                    fundo.paste((0, 0, 0), (200, 360, 450, 441))
                return ImageChops.offset(fundo, 0, foto.get("dy", 0))
            return ImageChops.offset(mapa(), 0, 3 if t == 800 else 0)

        with patch("experimento.jpeg_conferido", side_effect=lambda f: f["t"] != ausente), \
                patch("experimento._abrir", side_effect=abrir):
            resultado = experimentar(sessao, cenas, defesa, trecho_curto=trecho_curto)
        self.assertEqual((sessao, defesa), antes)
        self.assertEqual(json.loads(json.dumps(resultado, allow_nan=False)), resultado)
        return resultado

    def test_ponto_confirmado_na_vitoria_nao_prova_persistencia(self):
        r = self.analisar(self.cenas)
        self.assertEqual(r["estado"], "estimado")
        self.assertEqual(r["vertical"], 3)
        self.assertEqual(r["pontos"], [dict(x=313, y=338, dx=0, dy=3, passo=6)])
        self.assertNotIn("reinicio", r)
        self.assertEqual([p["foto"] for p in r["evidencias"]], [7, 9])

    def test_reinicio_estavel_e_terreno_sem_flores(self):
        r = self.analisar(self.cenas + volta())
        self.assertEqual(r["vertical"], 3)
        self.assertEqual(r["reinicio"]["verticais"], [0, 0])
        self.assertEqual([p["t"] for p in r["evidencias"]], [600, 800, 1200, 1800, 3800])

    def test_trecho_curto_explicito_mede_sem_projetar(self):
        fotos = self.cenas[-3:] + volta()
        for q, dy in zip(fotos[-3:], (2, 2, 3)):
            q["dy"] = dy
        self.assertEqual(self.analisar(fotos)["evidencias"], [])
        r = self.analisar(fotos, trecho_curto=True)
        self.assertEqual(r["estado"], "pendente")
        self.assertIn("Primeira vitória", r["motivo"])
        self.assertEqual(r["pontos"], [])
        self.assertEqual(r["vertical"], 3)
        self.assertEqual(r["reinicio"]["verticais"], [2, 3])

    def test_uma_partida_incompleta_nao_herda_a_vitoria_anterior(self):
        anterior = self.cenas[-3:]
        principal = [dict(q, t=q["t"] + 900) for q in rodada()]
        for final in ([], [principal[-2]], [dict(principal[-1], t=1600)]):
            fotos = anterior + principal[:-2] + final
            for curta in (False, True):
                with self.subTest(final=final, curta=curta):
                    r = self.analisar(fotos, trecho_curto=curta)
                    self.assertEqual(r["evidencias"], [])
                    self.assertNotIn("vertical", r)
                    self.assertNotIn("reinicio", r)
        r = self.analisar(anterior + principal)
        self.assertEqual([p["t"] for p in r["evidencias"]], [1500, 1700])

    def test_sem_horarios_originais_mede_so_terreno(self):
        r = self.analisar(self.cenas, originais=False)
        self.assertEqual(r["pontos"], [])
        self.assertEqual(r["vertical"], 3)

    def test_formacao_sem_foto_anterior_independente_nao_vincula_passo(self):
        self.cenas[4]["repetida"] = True
        self.assertEqual(self.analisar(self.cenas)["pontos"], [])

    def test_nao_aceitar_movimento_transitorio_ou_intermediario(self):
        for deltas in ((3, 3, 0, 0), (0, 0, 3, 0), (0, 1, 2, 1)):
            with self.subTest(deltas=deltas):
                fotos = [cena(t, "ligado", dy=dy) for t, dy in zip((1800, 1960, 3000, 4000), deltas)]
                r = self.analisar(self.cenas + [cena(1200, "nivel")] + fotos)
                self.assertEqual(r["reinicio"]["estado"], "pendente")
                self.assertNotIn("verticais", r["reinicio"])

    def test_so_a_obstrucao_inicial_pode_ceder_a_um_trecho_livre(self):
        fotos = volta() + [cena(4800, "ligado")]
        fotos[1]["oculta"] = True
        r = self.analisar(self.cenas + fotos)
        self.assertEqual(r["reinicio"]["verticais"], [0, 0])
        self.assertEqual([p["t"] for p in r["evidencias"][-2:]], [2800, 4800])
        for i in (1, 2):
            with self.subTest(i=i):
                fotos = volta()
                fotos[i]["oculta"] = True
                r = self.analisar(self.cenas + fotos)
                self.assertEqual(r["reinicio"]["estado"], "pendente")
                self.assertNotIn("verticais", r["reinicio"])

    def test_nao_misturar_fotos_modificadas(self):
        for t in (600, 800, 1200, 1800, 2800, 3800):
            with self.subTest(t=t):
                r = self.analisar(self.cenas + volta(), ausente=t)
                if t <= 800:
                    self.assertEqual(r["pontos"], [])
                    self.assertNotIn("vertical", r)
                else:
                    self.assertEqual(r["reinicio"]["estado"], "pendente")
                    self.assertTrue(r["pontos"])

    def test_painel_sem_retrato_nao_pode_ser_pulado_ate_a_star(self):
        fotos = rodada()
        fotos.insert(3, cena(275, painel_aberto=True))
        self.assertEqual(_plantios(fotos, self.acoes, fotos[1], fotos[6], fotos[7]), [])

    def test_falta_de_painel_selecao_ambigua_ou_flor_ja_presente(self):
        for i, campos in ((2, dict(centros=None)), (2, dict(centros=FLORES)),
                          (2, dict(quebra=True)), (3, dict(quebra=True)),
                          (2, dict(t=250)), (2, dict(gerente=True)),
                          (3, dict(unidade="bronze")), (3, dict(notas={})),
                          (5, dict(centros=[(308, 333), (324, 338)])),
                          (6, dict(centros=[(321, 342)]))):
            with self.subTest(i=i, campos=campos):
                fotos = rodada()
                fotos[i].update(campos)
                self.assertEqual(_plantios(fotos, self.acoes, fotos[1], fotos[5], fotos[6]), [])

    def test_sem_vitoria_continua_nao_comparar(self):
        for i, q in ((6, cena(600, "plantio")), (7, cena(700, "resultado", "derrota")),
                     (8, cena(800, "vitoria", "nivel")), (8, cena(2500, "resultado", "vitoria"))):
            fotos = rodada()
            fotos[i] = q
            self.assertEqual(self.analisar(fotos)["evidencias"], [])

    def test_interrupcao_na_partida_ou_entre_titulo_e_botao(self):
        for i in (2, 7, 8):
            with self.subTest(i=i):
                fotos = rodada()
                fotos[i]["quebra"] = True
                self.assertEqual(self.analisar(fotos)["evidencias"], [])
        fotos = rodada()
        fotos.insert(-1, cena(750))
        self.assertEqual(self.analisar(fotos)["evidencias"], [])
        self.assertEqual(self.analisar(fotos[-4:], trecho_curto=True)["evidencias"], [])

    def test_exigir_cobertura_temporal_e_conferir_depois_do_minimo(self):
        voto, a, b, c = volta()
        for trecho in ([voto, a, b], [voto, a, b, dict(c, t=3799)],
                       [voto, a, b, dict(c, repetida=True)],
                       [voto, a, b, c, cena(4400, "nivel")],
                       [voto, a, b, c, cena(4400, "ligado", quebra=True)],
                       [voto, a, b, c, cena(4400, "resultado")],
                       [voto, a, b, c, cena(4400, "ligado", "desligado")],
                       [voto, a, b, c, cena(4400, "ligado", gerente=True)]):
            with self.subTest(trecho=trecho):
                self.assertIsNone(_reinicio(self.cenas + trecho, self.cenas[-1]))

    def test_prazo_do_primeiro_botao_preserva_a_janela_de_uma_volta_tardia(self):
        botoes = [cena(t, "resultado", "vitoria") for t in range(1800, 29_000, 1000)]
        fotos = self.cenas + botoes + [cena(29_800, "nivel")]
        for atraso in (0, 1):
            livres = [cena(30_800 + atraso + i * 1000, "ligado") for i in range(3)]
            r = self.analisar(fotos + livres)
            # A foto de comparação usa o segundo botão. O primeiro inicia o prazo.
            self.assertEqual(r["evidencias"][1]["t"], 1800)
            if atraso:
                self.assertNotIn("reinicio", r)
            else:
                self.assertEqual(r["reinicio"]["verticais"], [0, 0])

    def test_nao_pular_voto_nem_aceitar_duas_copias_ou_conflitos(self):
        voto, a, b, c = volta()
        for trecho in ([a, b, c], [voto, a, dict(b, repetida=True), c],
                       [voto, a, dict(b, t=3400), c], [dict(voto, quebra=True), a, b, c],
                       [cena(900, "resultado", "nivel"), voto, a, b, c],
                       [voto, cena(1300, "ligado", "desligado"), a, b, c],
                       [voto, cena(1300, painel_aberto=True), a, b, c],
                       [voto, cena(1300, "plantio"), a, b, c],
                       [voto, cena(1400), cena(1500, "nivel"), a, b, c]):
            with self.subTest(trecho=trecho):
                self.assertIsNone(_reinicio(self.cenas + trecho, self.cenas[-1]))

    def test_permitir_carregamento_mas_nao_onda_ou_auto_skip_conflitante_ate_o_fim_do_voto(self):
        fotos = self.cenas + [cena(1000)] + volta()
        self.assertIsNotNone(_reinicio(fotos, self.cenas[-1]))
        for sinais in (("chegada",), ("ligado", "desligado")):
            for momento in (cena(1000, *sinais), cena(1000, "nivel", *sinais), cena(1300, "nivel", *sinais)):
                with self.subTest(momento=momento):
                    trecho = sorted([momento] + volta(), key=lambda q: q["t"])
                    self.assertIsNone(_reinicio(self.cenas + trecho, self.cenas[-1]))
