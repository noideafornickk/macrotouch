"""Fotos sintéticas, sem janela, captura ou executor."""
import json
from random import Random
import unittest
from unittest.mock import patch

from PIL import Image, ImageChops

from deslocamento import _BUSCA, _encaixe, estimar, na_margem
from test_formacao import GRAMA, terreno


FLORES = [(307, 332), (391, 312)]
PONTOS = [(313, 338), (395, 317)]


def mapa(flores=FLORES):
    imagem = terreno(flores)
    imagem.paste((40, 46, 44), (200, 375, 450, 421))
    # Marcas não periódicas e independentes nos três locais do cenário.
    rng = Random(772)
    for x, y in ((155, 299), (350, 70), (578, 92)):
        textura = Image.frombytes("RGB", (58, 30), rng.randbytes(58 * 30 * 3))
        imagem.paste(textura, (x, y))
    return imagem


class DeslocamentoTest(unittest.TestCase):
    def pendente(self, a, b, pontos=PONTOS):
        leitura = estimar(a, b, pontos)
        self.assertEqual(leitura["estado"], "pendente")
        self.assertEqual(leitura["pontos"], [])
        self.assertTrue(leitura["motivo"])

    def test_deslocamento_pequeno_nos_dois_sentidos_e_cena_estavel(self):
        a = mapa()
        conteudo = a.tobytes()
        for dx, dy in ((3, 4), (-5, -3), (0, 0)):
            with self.subTest(dx=dx, dy=dy):
                b = ImageChops.offset(a, dx, dy)
                leitura = estimar(a, b, list(PONTOS))
                self.assertEqual(leitura["estado"], "estimado", leitura)
                self.assertEqual(len(leitura["referencias"]), 3)
                self.assertEqual(len(leitura["pista"]), 7)
                self.assertEqual(leitura["pontos"], [
                    dict(x=x, y=y, dx=dx, dy=dy) for x, y in PONTOS])
                self.assertEqual(json.loads(json.dumps(leitura, allow_nan=False)), leitura)
                self.assertEqual(a.tobytes(), conteudo)

    def test_foto_ausente_truncada_ou_fora_do_perfil(self):
        a = mapa()
        fechada = a.copy()
        fechada.close()
        for b in (None, fechada, a.convert("L"), a.crop((0, 0, 1366, 704)),
                  Image.new("RGB", a.size)):
            self.pendente(a, b)
            self.pendente(b, a)

    def test_marcos_divergem_moderadamente_e_a_pista_confirma_a_altura(self):
        # Posição horizontal interpolada entre os dois marcos de cada lado.
        # A posição vertical vem do caminho, sem copiar a altura dos marcos.
        a = mapa()
        b = mapa([(310, 335), (393, 315)])
        b.paste(GRAMA, (200, 375, 450, 421))
        b.paste((40, 46, 44), (200, 378, 450, 424))
        for caixa, dx in (((135, 280, 240, 360), 5), ((328, 47, 430, 160), 2),
                          ((550, 70, 670, 150), -1)):
            b.paste(ImageChops.offset(a, dx, 5).crop(caixa), caixa[:2])
        leitura = estimar(a, b, PONTOS)
        self.assertEqual([(p["dx"], p["dy"]) for p in leitura["pontos"]], [(3, 3), (2, 3)])

    def test_nenhuma_correcao_de_interface_pista_ou_painel(self):
        a = mapa()
        for p in ((431, 331), (520, 265), (390, 390), (100, 310), (310, 600),
                  (True, 320), (303, 311.5)):
            self.assertFalse(na_margem(*p))
            self.pendente(a, a, [PONTOS[0], p])
        for pontos in ([], None, [PONTOS[0]] * 6, [None], [(300,)], ["ab"]):
            self.pendente(a, a, pontos)

    def test_uma_flor_nao_confirma_dois_cliques_ou_uma_flor_oculta(self):
        a = mapa()
        self.pendente(a, a, [PONTOS[0], (310, 336)])
        self.pendente(a, mapa(FLORES[:1]))
        self.pendente(a, mapa([FLORES[0], (399, 314)]))
        # Centro fora da área segura mesmo que o clique esteja dentro.
        b = mapa([(425, 312)])
        self.pendente(b, b, [(419, 312)])

    def test_cenario_distante_pista_oculta_ou_sem_apoio_local(self):
        a = mapa()
        for x, y in ((9, 0), (0, 9), (-13, -5)):
            self.pendente(a, ImageChops.offset(a, x, y))
        b = a.copy()
        b.paste(GRAMA, (200, 370, 450, 430))
        self.pendente(a, b)
        # Restam cinco colunas de pista, todas à esquerda do segundo alvo.
        b = a.copy()
        b.paste(GRAMA, (393, 370, 450, 430))
        self.pendente(a, b)

    def test_textura_ambigua_ou_ausente(self):
        a = mapa()
        a.paste(GRAMA, (550, 70, 670, 150))
        self.pendente(a, a)
        for x in range(550, 670, 5):
            a.paste((0, 0, 0), (x, 70, x + 2, 150))
        self.pendente(a, a)

    def test_ponta_do_galho_sem_textura_ou_periodica_bloqueia_todo_o_lote(self):
        a = mapa()
        a.paste(GRAMA, (168, 286, 240, 345))
        self.pendente(a, a)
        for x in range(168, 240, 6):
            a.paste((0, 0, 0), (x, 286, x + 3, 345))
        self.pendente(a, a)

    def test_mediana_entre_picos_deve_ser_um_maximo_medido(self):
        textura = mapa().crop((170, 290, 230, 340))
        eixo = range(-_BUSCA, _BUSCA + 1)
        notas = [96 if (x, y) in ((-1, 1), (1, -1)) else 70 for x in eixo for y in eixo]
        with patch("deslocamento._nota", side_effect=notas):
            self.assertIsNone(_encaixe(textura, textura))

    def test_conflito_entre_pista_e_marcos_ou_entre_os_proprios_marcos(self):
        a = mapa()
        b = a.copy()
        b.paste((40, 46, 44), (200, 381, 450, 427))
        b.paste(GRAMA, (200, 375, 450, 381))
        self.pendente(a, b)
        c = a.copy()
        c.paste(ImageChops.offset(a, -5, 0).crop((135, 280, 240, 365)), (135, 280))
        c.paste(ImageChops.offset(a, 5, 0).crop((550, 70, 670, 150)), (550, 70))
        self.pendente(a, c)
