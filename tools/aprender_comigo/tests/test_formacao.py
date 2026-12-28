"""Formações sintéticas, sem gravar, importar imagens pessoais ou enviar comandos."""
import unittest

from PIL import Image, ImageDraw

from formacao import confirmar_formacao, localizar_flores, mesma_formacao
from inicio import LACUNA


CENTROS = [(254, 325), (342, 304), (403, 258), (404, 363), (607, 211)]
GRAMA = (15, 96, 40)


def terreno(centros, miolo=(32, 30, 14)):
    imagem = Image.new("RGB", (1366, 705), GRAMA)
    tela = ImageDraw.Draw(imagem)
    for x, y in centros:
        tela.ellipse((x - 14, y - 11, x + 14, y + 11), fill=(245, 230, 100))
        tela.ellipse((x - 10, y - 7, x + 10, y + 7), fill=(137, 108, 12))
        tela.ellipse((x - 3, y - 2, x + 3, y + 2), fill=miolo)
    return imagem


def cena(t, centros=CENTROS, **campos):
    return {"t": t, "notas": {"ligado": 97}, "centros": centros, **campos}


def ler(*fotos):
    confirmar_formacao(fotos)
    return [q["cinco_entrada"] for q in fotos]


class FloresTest(unittest.TestCase):
    def test_centros_em_posicoes_livres_e_fora_da_interface(self):
        extras = [(50, 322), (310, 62), (560, 608), (1128, 321)]
        self.assertEqual(localizar_flores(terreno(CENTROS + extras)), CENTROS)
        self.assertEqual(localizar_flores(terreno(CENTROS[:2])), CENTROS[:2])

    def test_imagem_ausente_incompativel_ou_saturada(self):
        for img in (None, Image.new("RGB", (800, 600)), Image.new("L", (1366, 705)),
                    Image.new("RGB", (1366, 705), (245, 230, 100))):
            self.assertEqual(localizar_flores(img), [])

    def test_sem_miolo_escuro_manchas_ou_decoracoes(self):
        self.assertEqual(localizar_flores(terreno(CENTROS[:1], miolo=(74, 72, 8))), [])
        img = terreno(CENTROS[:1], miolo=GRAMA)
        tela = ImageDraw.Draw(img)
        tela.rectangle((295, 237, 332, 259), fill=(235, 228, 105))
        tela.ellipse((379, 258, 408, 280), fill=(129, 111, 3))
        tela.rectangle((300, 405, 528, 411), fill=(241, 228, 93))
        self.assertEqual(localizar_flores(img), [])

    def test_seta_dourada_persistente_sobre_piso_escuro_nao_completa_a_formacao(self):
        fotos = []
        for t, x in [(0, 318), (700, 317)]:
            img = terreno(CENTROS[:4])
            tela = ImageDraw.Draw(img)
            tela.rectangle((255, 390, 410, 440), fill=(40, 46, 44))
            # O vão do chevron deixa o piso escuro à mostra no centro.
            for deslocamento, cor in [(0, (139, 112, 20)), (-3, (242, 223, 94))]:
                a = x + deslocamento
                tela.polygon([(a - 11, 409), (a + 1, 409), (a + 14, 419),
                              (a + 1, 429), (a - 11, 429), (a + 2, 419)], fill=cor)
            centros = localizar_flores(img)
            self.assertEqual(centros, CENTROS[:4])
            fotos.append(cena(t, centros))
        self.assertEqual(ler(*fotos), [None, None])

    def test_borda_da_regiao_e_flores_encostadas(self):
        # Uma pétala cortada ou dois contornos unidos não provam uma planta.
        self.assertEqual(localizar_flores(terreno([(224, 230), (400, 333), (427, 333)])), [])

    def test_a_sexta_flor_nao_pode_ser_descartada_para_forcar_cinco(self):
        pontos = localizar_flores(terreno(CENTROS + [(480, 254)]))
        self.assertEqual(len(pontos), 6)
        self.assertEqual(ler(cena(0, pontos), cena(400, pontos)), [None, None])


class FormacaoTest(unittest.TestCase):
    def test_ordem_indiferente_e_tolerancia_circular(self):
        atuais = [(x + 6, y) for x, y in CENTROS[::-1]]
        self.assertTrue(mesma_formacao(CENTROS, atuais))
        atuais[0] = (atuais[0][0], atuais[0][1] + 1)
        self.assertFalse(mesma_formacao(CENTROS, atuais))

    def test_duplicatas_contagem_e_coordenadas_invalidas(self):
        for erro in (CENTROS[0], (255, 325), (0, 0), (300,), (None, 325), (254.5, 325)):
            falsos = CENTROS[:-1] + [erro]
            self.assertFalse(mesma_formacao(falsos, falsos))
        self.assertFalse(mesma_formacao(None, CENTROS))
        self.assertFalse(mesma_formacao(CENTROS[:4], CENTROS[:4]))

    def test_integracao_duas_fotos_sem_antecipar_a_primeira(self):
        novas = [(x - 3, y + 2) for x, y in CENTROS]
        fotos = [cena(t, localizar_flores(terreno(pontos)))
                 for t, pontos in [(0, CENTROS), (400, novas), (800, novas[:4])]]
        self.assertEqual(ler(*fotos), [None, True, None])
        self.assertEqual(ler(*fotos[1:]), [None, None])

    def test_nao_combina_partes_de_posicoes_diferentes(self):
        outra = CENTROS[:4] + [(452, 291)]
        self.assertEqual(ler(cena(0, CENTROS[1:]), cena(100), cena(200, outra), cena(300, outra)),
                         [None, None, None, True])

    def test_lacuna_foto_ilegivel_ou_troca_de_contexto(self):
        for intervalo in (0, -1, LACUNA + 1):
            self.assertEqual(ler(cena(100), cena(100 + intervalo)), [None, None])
        self.assertEqual(ler(cena(0), cena(LACUNA)), [None, True])
        for conflito in ({"notas": {}}, {"centros": None}, {"unidade": "bronze"}, {"painel_aberto": True},
                         *({"notas": {k: 100}} for k in ("selecao", "colocada", "resultado", "nivel"))):
            self.assertEqual(ler(cena(0), cena(200, **conflito), cena(400)), [None, None, None])

    def test_copias_nao_criam_confirmacao_nem_prorrogam_evidencia(self):
        self.assertEqual(ler(cena(0), cena(100, repetida=True), cena(200),
                             cena(300, repetida=True), cena(200 + LACUNA + 1, repetida=True)),
                         [None, None, True, True, None])

    def test_retomada_exige_duas_fotos_do_novo_trecho(self):
        self.assertEqual(ler(cena(0), cena(100, quebra=True), cena(200)), [None, None, True])
        self.assertEqual(ler(cena(0), cena(100, quebra=True, repetida=True), cena(200)),
                         [None, None, None])
