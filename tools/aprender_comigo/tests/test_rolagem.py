"""Da leitura de cada foto até a decisão e as evidências do relatório."""
import unittest

from estrategias import conferir_lista, formacao_estavel, observar_defesa
from formacao import confirmar_formacao
from relatar import _antecipacao, _defesa, _intercalar, _trilha, descrever
from test_percurso import cena, gerente, painel


CENTROS = [(275, 310), (324, 281), (390, 318), (462, 310), (512, 241)]


def lista(t, pos, **campos):
    linhas = [dict(indice=i, nivel=5, estrela=True) for i in pos]
    return gerente(t, **{**dict(lista=dict(total=5, linhas=linhas),
                                 centros=CENTROS, saldo=6019), **campos})


def analisar(cenas):
    fotos = [cena(0, "nivel"), painel(100), cena(200, centros=CENTROS), *cenas]
    confirmar_formacao(fotos)
    return observar_defesa(fotos)


def etapas(d, *tempos):
    antecipacao = _antecipacao(d, [dict(t=t, tecla="2") for t in tempos], True)
    return {e["id"]: e for e in _defesa(d, antecipacao, [])}


def percurso(cenas):
    fotos = [cena(0, "nivel"), cena(50, "ligado", "chegada"), painel(100), *cenas]
    confirmar_formacao(fotos)
    inicio = dict(voto=fotos[0], ligado=fotos[1], chegada=fotos[1], painel=fotos[2])
    ritmos = [dict(estado="observado", resumo="Compra confirmada.", antecedencia=20)]
    sessao = dict(relogio=dict(originais=True, fim=4000), lacunas=0,
                  acoes=[dict(n=1, t=2900, duracao=50, pausa=0, tecla="2")])
    return descrever(5, sessao, fotos, inicio, ritmos, observar_defesa(fotos))


class RolagemTest(unittest.TestCase):
    def setUp(self):
        self.topo = lista(300, (1, 2))
        self.meio = lista(1300, (3, 4))
        self.fim = lista(2300, (4, 5))
        self.todas = [self.topo, self.meio, self.fim]
        self.bronze = cena(3100, unidade="bronze")

    def test_primeira_oportunidade_e_provas_sem_contar_duas_vezes(self):
        d = analisar([*self.todas, self.bronze])
        self.assertIs(d["eventos"]["cinco_max"], self.fim)
        self.assertIs(d["linhas"][4], self.fim)
        self.assertNotIn("saldo_confirmado", d["eventos"])
        self.assertEqual(_antecipacao(d, [dict(t=3000, tecla="2")], True), 700)
        resultado = etapas(d, 3000)
        self.assertEqual(list(resultado)[:3], ["defesa", "geral", "espera"])
        self.assertEqual(resultado["defesa"]["estado"], "observado")
        self.assertEqual(resultado["espera"]["estado"], "observado")
        self.assertEqual(resultado["espera"]["linhasMaximas"], [1, 2, 3, 4, 5])
        self.assertEqual([e["foto"] for e in resultado["espera"]["evidencias"]],
                         [q["n"] for q in self.todas])

    def test_saldo_e_auto_nao_substituem_a_quinta_linha(self):
        fotos = [lista(300, (1, 2), saldo=41000), lista(1200, (1, 2), saldo=45000),
                 lista(1700, (3, 4), saldo=46000), lista(2300, (3, 4), saldo=47000)]
        d = analisar([*fotos, self.bronze])
        self.assertEqual(len(d["linhas"]), 4)
        self.assertNotIn("cinco_max", d["eventos"])
        self.assertEqual(etapas(d, 2900)["espera"]["estado"], "estimado")

    def test_sem_saldo_suficiente_ou_legivel_nao_avanca(self):
        for saldo in (None, 6018):
            self.fim["saldo"] = saldo
            vistas, q = conferir_lista(self.todas)
            self.assertEqual(len(vistas), 5)
            self.assertIsNone(q)
        suficiente = lista(2700, (4, 5))
        self.assertIs(conferir_lista([*self.todas, suficiente])[1], suficiente)

    def test_conflito_ou_corte_invalida_a_abertura(self):
        for invalida in [cena(800), dict(n=801, t=800, notas={}), cena(800, "nivel"),
                         cena(800, "resultado"), lista(800, (1, 2), auto_geral=None),
                         lista(800, (1, 2), gerente=False), lista(800, (2, 2)),
                         lista(800, (0, 1)), lista(800, (2, None)), lista(800, (1, 3)),
                         lista(800, (1, 2), cinco_entrada=None), lista(800, (1, 2), quebra=True),
                         lista(800, (1, 2), lista=dict(total=6, linhas=[]))]:
            with self.subTest(invalida=invalida):
                fotos = [self.topo, invalida, self.meio, self.fim]
                self.assertIsNone(conferir_lista(fotos)[1])
        for troca in (dict(estrela=None), dict(nivel=None), dict(nivel=4)):
            meio = lista(1300, (3, 4))
            meio["lista"]["linhas"][0].update(troca)
            self.assertIsNone(conferir_lista([self.topo, meio, self.fim])[1])

    def test_bronze_ja_selecionada_mas_manager_ainda_visivel(self):
        self.fim["notas"]["plantio"] = 100
        d = analisar([*self.todas, lista(2500, (4, 5)), self.bronze])
        self.assertNotIn("cinco_max", d["eventos"])
        self.assertNotIn("saldo_confirmado", d["eventos"])

    def test_timing_rejeita_empate_tecla_anterior_ou_duplicada(self):
        d = analisar([*self.todas, self.bronze])
        for tempos in [(), (1550,), (2300,), (2800, 3000)]:
            self.assertEqual(etapas(d, *tempos)["espera"]["estado"], "pendente")

    def test_outra_formacao_nao_herda_as_linhas(self):
        outras = [(x + 20, y) for x, y in CENTROS]
        troca = [cena(400, centros=outras), lista(700, (1, 2), centros=outras),
                 lista(1100, (3, 4), centros=outras), lista(1550, (4, 5), centros=outras)]
        d = analisar([self.topo, *troca, self.bronze])
        self.assertNotIn("cinco_max", d["eventos"])

    def test_expiracao_nao_renova_com_imagens_identicas(self):
        fotos = [self.topo, self.meio, lista(2300, (3, 4)), lista(3400, (3, 4)),
                 lista(4400, (3, 4)), lista(5301, (4, 5))]
        self.assertIsNone(conferir_lista(fotos)[1])
        self.fim["repetida"] = True
        self.assertIsNone(conferir_lista(self.todas)[1])
        self.assertIsNone(conferir_lista([self.topo, lista(1801, (3, 4)), self.fim])[1])

    def test_lacuna_entre_niveis_e_reforcos_impede_encadeamento(self):
        d = analisar([*self.todas, cena(4000, unidade="bronze"), cena(4400, unidade="soul")])
        trilha = _defesa(d, 200, [])
        self.assertEqual(_trilha(trilha, d["bloqueio"]), "Bronze e Soulshard")
        self.assertEqual(trilha[3]["estado"], "bloqueado")
        self.assertEqual(trilha[4]["vinculo"], "isolado")

    def test_auto_antes_da_segunda_foto_da_defesa_no_manager(self):
        r = percurso([gerente(200, auto_geral=False, centros=CENTROS[:4]),
                      gerente(250, duas_max=False, centros=CENTROS),
                      *self.todas, self.bronze, cena(3200, unidade="soul"),
                      gerente(3300, auto_geral=False), gerente(3400), cena(3500, unidade="witch")])
        etapas = r["etapas"]
        ids = [e["id"] for e in etapas]
        self.assertEqual(ids[2:7], ["geral", "defesa", "espera", "dupla", "geral-2"])
        self.assertEqual(len(ids), len(set(ids)))
        self.assertEqual([e["seguinte"] for e in etapas], ids[1:] + [None])
        self.assertTrue(all(e["vinculo"] == "acompanhado" for e in etapas[:7]))
        self.assertEqual([p["t"] for p in etapas[2]["evidencias"]], [200, 250])
        self.assertEqual([p["t"] for p in etapas[3]["evidencias"]], [250, 300])
        self.assertEqual(etapas[4]["linhasMaximas"], [1, 2, 3, 4, 5])
        self.assertEqual(r["metas"]["ativacoesGerais"], 2)

    def test_defesa_e_auto_na_mesma_foto_preservam_a_ordem_de_revisao(self):
        r = percurso([gerente(200, auto_geral=False, centros=CENTROS), *self.todas, self.bronze])
        defesa, auto, espera = r["etapas"][2:5]
        self.assertEqual([e["id"] for e in (defesa, auto, espera)], ["defesa", "geral", "espera"])
        self.assertEqual(defesa["evidencias"][-1]["foto"], auto["evidencias"][-1]["foto"])
        self.assertEqual(r["metas"]["ativacoesGerais"], 1)

    def test_auto_anterior_nao_antecipa_pausa_da_evolucao(self):
        for duas in (False, True):
            with self.subTest(duas=duas):
                r = percurso([gerente(200, auto_geral=False), gerente(300, duas_max=duas, centros=CENTROS),
                              cena(400, centros=CENTROS), cena(1500), cena(2400), self.bronze])
                auto, defesa, espera, dupla = r["etapas"][2:6]
                self.assertEqual([e["id"] for e in (auto, defesa, espera)], ["geral", "defesa", "espera"])
                self.assertEqual(defesa["vinculo"], "acompanhado")
                self.assertEqual(espera["vinculo"], "pausa")
                self.assertEqual(dupla["vinculo"], "isolado")
                self.assertEqual([p["t"] for p in espera["evidencias"]], [300, 400] if duas else [])

    def test_defesa_incompleta_preserva_a_pausa_e_isola_a_formacao_tardia(self):
        for parcial in (False, True):
            with self.subTest(parcial=parcial):
                r = percurso([gerente(200, auto_geral=False), gerente(300, duas_max=False),
                              cena(400, centros=CENTROS[:4] if parcial else []),
                              cena(1200), cena(2300), self.bronze,
                              cena(3200, centros=CENTROS), cena(3300, centros=CENTROS)])
                ids = [e["id"] for e in r["etapas"]]
                self.assertEqual(ids[2:4], ["geral", "defesa"] if parcial else ["defesa", "geral"])
                self.assertEqual(r["metas"]["primeiraPausa"], "Defesa na entrada")
                inicial = r["etapas"][ids.index("defesa")]
                self.assertEqual([p["t"] for p in inicial["evidencias"]], [400] if parcial else [])
                self.assertEqual(r["etapas"][ids.index("formacao-tardia")]["vinculo"], "isolado")

    def test_flores_depois_da_bronze_nao_antecipam_a_defesa(self):
        fotos = [cena(0, "nivel"), painel(100), cena(200, centros=CENTROS[:4]),
                 cena(300, unidade="bronze"), cena(400, centros=CENTROS), cena(500, centros=CENTROS)]
        confirmar_formacao(fotos)
        d = observar_defesa(fotos)
        self.assertFalse(formacao_estavel(d))
        trilha = list(_intercalar(_defesa(d, None, [])))
        inicial = trilha[0]
        self.assertEqual(_trilha(trilha), "Defesa na entrada")
        self.assertEqual([p["t"] for p in inicial["evidencias"]], [200])
        self.assertEqual(inicial["evidencias"][0]["centros"], CENTROS[:4])
        ultima = trilha[-1]
        self.assertEqual(ultima["id"], "formacao-tardia")
        self.assertEqual(ultima["vinculo"], "isolado")
        self.assertEqual([p["t"] for p in ultima["evidencias"]], [400, 500])
