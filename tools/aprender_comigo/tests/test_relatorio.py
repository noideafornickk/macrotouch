"""Fronteiras do arquivo de estudo. Nenhuma captura real é necessária."""
import base64
import hashlib
import json
from pathlib import Path
import re
import unittest
from unittest.mock import patch

from simular import REPO, compilar, galeria, html, ler_cenas, perfil, salvar


class RelatorioTest(unittest.TestCase):
    def test_trecho_curto_so_na_comparacao_explicita(self):
        for n in (3, 5):
            with self.subTest(n=n), self.assertRaisesRegex(ValueError, "trecho curto"):
                compilar([None] * n, trecho_curto=True)
        sessao = dict(relogio={}, fotos=[], acoes=[])
        with patch("simular.ler", return_value=sessao), patch("simular.perfil"), \
                patch("simular.ler_cenas", side_effect=[([], n) for n in range(4)]), \
                patch("simular.descrever", side_effect=[dict(alertas=[], papel="Calibração") for _ in range(4)]), \
                patch("simular.experimentar") as medir:
            relatorio, _ = compilar([None] * 4, trecho_curto=True)
        self.assertEqual([c.kwargs["trecho_curto"] for c in medir.call_args_list], [False, False, False, True])
        self.assertEqual(relatorio["sessoes"][-1]["papel"], "Trecho curto")
        self.assertTrue(relatorio["sessoes"][-1]["alertas"])

    def test_imagem_repetida_transporta_interrupcao(self):
        fotos = [dict(n=1, t=0), dict(n=2, t=100, quebra=True)]
        with patch("simular.ler_jpeg", return_value=b"a"), patch("simular._abrir"), \
                patch("simular.LeitorSinais") as sinais, patch("simular.LeitorPaineis") as paineis, \
                patch("simular.LeitorNumeros") as numeros:
            sinais.ler.return_value = {"ligado": 100}
            paineis.ler.return_value = numeros.ler.return_value = {}
            cenas, _ = ler_cenas(fotos, (sinais, paineis, numeros))
        self.assertTrue(cenas[1]["repetida"])
        self.assertEqual([q["quebra"] for q in cenas], [False, True])

    def test_uma_sessao_nao_pode_ser_contada_duas_vezes(self):
        with self.assertRaisesRegex(ValueError, "duas vezes"):
            perfil([{"sessao": n} for n in ("A", "B", "A")])

    def test_nao_pode_salvar_fotos_no_projeto(self):
        with patch.object(Path, "mkdir") as criar, self.assertRaises(ValueError):
            salvar(REPO / "qualquer", {}, [])
        criar.assert_not_called()

    def test_arquivo_trocado_entre_a_analise_e_a_galeria(self):
        resumo = {"etapas": [{"evidencias": [{"foto": 1}]}]}
        fotos = [{"assinatura": hashlib.sha256(b"original").digest()}]
        with patch("visao.ler_jpeg", side_effect=[b"troca", b"original"]):
            self.assertEqual(galeria(resumo, fotos), {})
            self.assertEqual(base64.b64decode(galeria(resumo, fotos)[1]), b"original")

    def test_experimento_reutiliza_foto_da_etapa_e_recusa_outra_trocada(self):
        resumo = dict(etapas=[dict(evidencias=[dict(foto=1)])],
                      experimento=dict(evidencias=[dict(foto=i) for i in (1, 2, 3)]))
        fotos = [dict(assinatura=hashlib.sha256(b).digest()) for b in (b"antes", b"fim", b"voto")]
        with patch("visao.ler_jpeg", side_effect=[b"antes", b"fim", b"outra"]) as leitura:
            imagens = galeria(resumo, fotos)
        self.assertEqual(leitura.call_count, 3)
        self.assertEqual({n: base64.b64decode(b) for n, b in imagens.items()}, {1: b"antes", 2: b"fim"})

    def test_copia_do_jpeg_nao_antecipa_a_foto_de_confirmacao(self):
        fotos = [dict(n=i+1, t=i*350) for i in range(4)]
        centros = [(275, 310), (324, 281), (390, 318), (462, 310), (512, 241)]
        with patch("simular.ler_jpeg", side_effect=[b"a", b"a", b"b", b"c"]), \
                patch("simular._abrir"), patch("simular.LeitorSinais") as sinais, \
                patch("simular.LeitorPaineis") as paineis, patch("simular.LeitorNumeros") as numeros:
            sinais.ler.return_value = {"ligado": 100}
            paineis.ler.return_value = dict(centros=centros)
            numeros.ler.return_value = {}
            cenas, _ = ler_cenas(fotos, (sinais, paineis, numeros))
        self.assertEqual([q["cinco_entrada"] for q in cenas], [None, None, True, True])
        self.assertEqual([q["base_formacao"] for q in cenas], [None, None, 0, 2])

    def test_texto_do_relatorio_nao_abre_um_script(self):
        texto = "</script><script>alert(1)</script>"
        dados = dict(versao=1, executavel=False, titulo=texto)
        doc = html(dados, [])
        self.assertNotIn(texto, doc)
        self.assertIn("connect-src 'none'", doc)
        trecho = re.search(r'id="dados">(.+?)</script>', doc)
        self.assertEqual(json.loads(trecho[1]), dados)
        self.assertNotIn("@@", doc)
        self.assertNotIn("data:image/jpeg;base64,/", doc)
