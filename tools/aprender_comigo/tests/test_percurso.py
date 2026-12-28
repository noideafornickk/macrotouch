"""Regressões com cenas em memória, sem macros, câmera ou executor."""
import unittest

from estrategias import associar_alvos, observar_defesa, oportunidade
from inicio import disponivel, observar, ritmos
from relatar import _antecipacao, _defesa, _fim, _intercalar, _realocacao, _trilha, descrever


def cena(t, *sinais, **campos):
    return dict(n=t + 1, t=t, notas={"outro": 0, **dict.fromkeys(sinais, 100)}, **campos)


def verde(t):
    q = cena(t, "selecao", "verde", "zero", saldo=500)
    q["notas"]["vermelho"] = 85
    return q


def painel(t):
    return cena(t, "colocada", unidade="star")


def clique(t):
    return dict(tipo="clique", t=t, x=1000, y=230, tecla="")


def gerente(t, **campos):
    padrao = dict(gerente=True, auto_geral=True, duas_max=True, cinco_entrada=True,
                  niveisVisiveis=[5, 5], saldo=40000)
    return cena(t, **{**padrao, **campos})


class InicioTest(unittest.TestCase):
    def setUp(self):
        self.preparo = [cena(0, "nivel"), cena(1000, "ligado", "chegada")]
        self.compra = self.preparo + [verde(1500), verde(1667), painel(2706)]

    def test_verde_sozinho_nao_satisfaz(self):
        for sinal, nota in (("zero", 84), ("uma", 85), ("selecao", 82),
                            ("verde", 84), ("vermelho", 91)):
            with self.subTest(sinal=sinal):
                q = verde(10)
                q["notas"][sinal] = nota
                self.assertFalse(disponivel(q))
        q = verde(20)
        q["saldo"] = 499
        self.assertFalse(disponivel(q))
        del q["notas"]["vermelho"]
        q["saldo"] = 500
        self.assertFalse(disponivel(q))

    def test_compara_preco_isolado_sem_promover_a_compra(self):
        q = verde(1400)
        q["notas"]["vermelho"] = 100
        r = ritmos(self.preparo + [q] + self.compra[2:], [clique(1546)], True)[1][0]
        self.assertTrue(r["descartouPreco"])
        self.assertEqual((r["precoIsolado"], r["proposta"]), (1400, 1500))

    def test_fotos_repetidas_e_painel_atrasado(self):
        ev, r = ritmos(self.compra, [clique(1546)], True)
        self.assertEqual(ev["compra"]["t"], 1500)
        self.assertEqual(ev["painel"]["t"], 2706)
        self.assertEqual((r[0]["estado"], r[0]["antecedencia"]), ("observado", 46))
        self.assertNotIn("ativar", ev)
        self.assertEqual((r[2]["estado"], r[2]["antecedencia"]), ("bloqueado", -121))

    def test_uma_unidade_depois_do_clique_nao_invalida_a_compra(self):
        cenas = self.compra[:3] + [cena(1667, "selecao", "uma"), painel(2706)]
        self.assertEqual(ritmos(cenas, [clique(1546)], True)[1][0]["estado"], "observado")
        self.assertEqual(ritmos(cenas, [clique(1700)], True)[1][0]["estado"], "bloqueado")

    def test_ativacao_uma_vez_e_sem_reativar_depois(self):
        cenas = [cena(0, "nivel"), cena(400, "desligado"), cena(800, "desligado"),
                 cena(1200, "ligado"), cena(1400, "desligado"), *self.compra[2:]]
        ev, motivo = observar(cenas)
        self.assertEqual(ev["ativar"]["t"], 400)
        self.assertNotIn("compra", ev)
        self.assertTrue(motivo)

    def test_descarte_entre_amostras_nao_vira_acerto(self):
        for sinais in (("resultado",), ("selecao", "uma"), ("nivel",), ("desligado",)):
            cenas = self.preparo + [cena(1100, *sinais)] + self.compra[2:]
            with self.subTest(sinais=sinais):
                r = ritmos(cenas, [clique(1546)], True)[1]
                self.assertEqual(r[1]["estado"], "bloqueado")

    def test_recusa_clicar_de_novo_quando_perdeu_a_primeira(self):
        ev, motivo = observar(self.preparo + [painel(1500), verde(1550), painel(1800)])
        self.assertNotIn("compra", ev)
        self.assertTrue(motivo)

    def test_sem_confirmacao_correspondente_nao_avanca(self):
        for amostras in ([cena(2000, "colocada", unidade="soul")],
                         [cena(2600), painel(4001)], [painel(3200)], [cena(2200, "resultado")]):
            ev, motivo = observar(self.compra[:3] + amostras)
            self.assertTrue(motivo)
            self.assertNotIn("painel", ev)

    def test_painel_conflitante_entre_clique_e_confirmacao_bloqueia_todos_os_ritmos(self):
        for conflito in (cena(1667, "colocada", unidade="soul"), cena(1667, "colocada"),
                         cena(1667, painel_aberto=True)):
            fotos = self.compra[:3] + [conflito, painel(2706)]
            for originais in (True, False):
                with self.subTest(conflito=conflito, originais=originais):
                    _, linhas = ritmos(fotos, [clique(1546)], originais)
                    self.assertTrue(all(r["estado"] != "observado" for r in linhas))
                    self.assertEqual(linhas[1]["estado"], "bloqueado")
                    self.assertIn("incompatível", linhas[1]["resumo"])

    def test_retrato_de_star_sem_confirmacao_so_pode_abrir_apos_o_clique(self):
        def retrato(t):
            return dict(verde(t), painel_aberto=True, unidade="star")

        antes = self.preparo + [retrato(1350), *self.compra[2:]]
        self.assertNotIn("compra", observar(antes)[0])
        depois = self.compra[:3] + [retrato(1667), painel(2706)]
        self.assertEqual(ritmos(depois, [clique(1546)], True)[1][0]["estado"], "observado")
        self.assertEqual(ritmos(depois, [clique(1700)], True)[1][0]["estado"], "bloqueado")

    def test_perda_de_foco_na_foto_omitida_interrompe_a_abertura(self):
        fotos = self.compra[:3] + [cena(1667, quebra=True), painel(2706)]
        _, linhas = ritmos(fotos, [clique(1546)], True)
        for r in linhas:
            self.assertIn("interrompida", r["resumo"])
            self.assertIsNone(r["antecedencia"])

    def test_ambiguidade_e_relogio_estimado(self):
        for cliques in ([], [clique(1500)], [clique(1480), clique(1546)], [clique(1460)]):
            self.assertEqual(ritmos(self.compra, cliques, True)[1][0]["estado"], "pendente")
        item = ritmos(self.compra, [clique(1546)], False)[1][0]
        self.assertIsNone(item["antecedencia"])
        self.assertEqual(item["estado"], "estimado")


class DefesaTest(unittest.TestCase):
    def setUp(self):
        self.inicio = [cena(0, "nivel"), painel(1000)]
        self.bronze = cena(2000, unidade="bronze", auto_bronze=True,
                           nivel_bronze=3, nivel=3, bronze_max=False)
        self.maximo = cena(3000, unidade="bronze", nivel_bronze=5, nivel=5, bronze_max=True)

    def test_indicio_exige_cada_condicao_e_persistencia(self):
        for campos in (dict(gerente=False), dict(auto_geral=None), dict(duas_max=False),
                       dict(cinco_entrada=None), dict(niveisVisiveis=[5, 4]), dict(saldo=None),
                       dict(saldo=39999)):
            with self.subTest(campos=campos):
                self.assertIsNone(oportunidade([gerente(0), gerente(500, **campos), gerente(1000)]))
        for t in (799, 1501):
            self.assertIsNone(oportunidade([gerente(0), gerente(t)]))
        self.assertIsNone(oportunidade([gerente(0, saldo=50000), gerente(800)]))
        self.assertEqual(oportunidade([gerente(0), gerente(800)])[1]["t"], 800)

    def test_janela_tardia_nao_explicaria_espera_anterior(self):
        for pausa in (self.bronze, cena(2000, unidade="witch"), cena(2000, "resultado"),
                      dict(n=2001, t=2000, notas={}), cena(2000, "nivel")):
            d = observar_defesa(self.inicio + [gerente(1300), pausa, gerente(2700), gerente(3500)])
            self.assertNotIn("saldo_confirmado", d["eventos"])

    def test_duas_variantes_sem_mesclar(self):
        d = observar_defesa(self.inicio + [self.bronze, self.maximo, cena(4200, unidade="witch"), gerente(5000)])
        self.assertEqual(d["estrategia"], "bronze")
        self.assertEqual(d["eventos"]["antes_reforcos"], self.maximo)
        self.assertNotIn("saldo_confirmado", d["eventos"])
        d = observar_defesa(self.inicio + [gerente(1100), gerente(1900), self.bronze, self.maximo])
        self.assertEqual(d["estrategia"], "star")
        self.assertEqual(d["eventos"]["saldo_confirmado"]["t"], 1900)
        self.assertNotIn("antes_reforcos", d["eventos"])

    def test_sem_uma_das_confirmacoes_nao_declara_evolucao_completa(self):
        for fim in ([self.maximo], [self.maximo, cena(4501, unidade="witch")],
                    [{**self.maximo, "nivel": 4}, cena(4000, unidade="witch")],
                    [cena(2500, unidade="witch"), self.maximo]):
            d = observar_defesa(self.inicio + [self.bronze] + fim)
            self.assertNotIn("antes_reforcos", d["eventos"])

    def test_antecipacao_so_com_tecla_unica_e_painel_na_mesma_rodada(self):
        d = observar_defesa(self.inicio + [gerente(1100), gerente(1900), self.bronze])
        tecla = dict(tecla="2", t=1950)
        self.assertEqual(_antecipacao(d, [tecla], True), 50)
        self.assertIsNone(_antecipacao(d, [tecla], False))
        self.assertIsNone(_antecipacao(d, [tecla, tecla], True))
        self.assertIsNone(_antecipacao(d, [dict(tecla="2", t=2400)], True))
        self.assertIsNone(_antecipacao({**d, "bloqueio": cena(1990)}, [tecla], True))
        self.assertIsNone(_antecipacao({**d, "unidades": {}}, [tecla], True))

    def test_realocacao_exige_painel_antes_de_x_e_fechamento(self):
        fotos = self.inicio + [painel(1200), cena(1500), cena(1800, cinco_entrada=True)]
        d = observar_defesa(fotos)
        x = dict(tecla="X", t=1300)
        self.assertEqual(len(_realocacao(fotos, d, [x], True)), 2)
        self.assertFalse(_realocacao(fotos, d, [x], False))
        self.assertFalse(_realocacao(fotos, d, [dict(tecla="X", t=2100)], True))
        fotos[3] = cena(1500, painel_aberto=True)
        self.assertFalse(_realocacao(fotos, d, [x], True))
        fotos[3] = painel(1500)
        self.assertFalse(_realocacao(fotos, d, [x], True))

    def test_alvo_persistente_conta_uma_vez_somente_no_retrato_correto(self):
        d = observar_defesa(self.inicio + [cena(1100, "alvo", unidade="soul"), cena(1200),
                            cena(1300, "alvo", unidade="trans"), cena(1400, "alvo", unidade="trans")])
        self.assertEqual([q["t"] for q in d["alvos"]], [1300])
        acoes = [dict(tecla="T", t=t) for t in (1210, 1260)]
        self.assertEqual(associar_alvos(acoes, d["alvos"], True)[1], [1301])
        self.assertFalse(associar_alvos(acoes, d["alvos"], False)[1])
        self.assertFalse(associar_alvos(acoes + [clique(1290)], d["alvos"], True)[1])
        self.assertFalse(associar_alvos(acoes, d["alvos"], True, cena(1280))[1])

    def test_botao_isolado_nao_confirma_resultado(self):
        for q in (cena(1600, "vitoria"), cena(1600, "derrota")):
            ev = observar_defesa(self.inicio + [q])["eventos"]
            self.assertEqual(_fim(ev, [], [], [], False, None)[1]["estado"], "pendente")

    def test_resultado_exige_titulo_continuo_e_botao_posterior(self):
        titulo = cena(1200, "resultado")
        botao = cena(1900, "resultado", "vitoria")

        def etapa(trecho):
            d = observar_defesa(self.inicio + trecho)
            return _fim(d["eventos"], [], [], [], True, d["bloqueio"])[1]

        self.assertEqual(etapa([titulo, cena(1500, "resultado"), botao])["estado"], "observado")
        self.assertIn("conflito", etapa([titulo, cena(1800, "derrota")])["resumo"])
        self.assertIn("juntos", etapa([botao])["resumo"])
        for trecho in ([botao], [titulo, cena(1400), botao], [titulo, cena(1900, "vitoria")],
                       [titulo, dict(botao, t=2701)], [titulo, dict(botao, quebra=True)],
                       [titulo, cena(1800, "resultado", "derrota", "vitoria")],
                       [titulo, cena(1600, "nivel"), botao], [titulo, cena(1600, "derrota")]):
            with self.subTest(trecho=trecho):
                self.assertEqual(etapa(trecho)["estado"], "pendente")

    def test_foco_interrompe_auto_e_evidencias_da_defesa(self):
        fotos = self.inicio + [gerente(1050, auto_geral=False), gerente(1100, quebra=True),
                               gerente(1900), self.bronze, self.maximo]
        d = observar_defesa(fotos)
        self.assertIs(d["bloqueio"], fotos[3])
        self.assertEqual(d["lotes"], [])
        self.assertNotIn("geral", d["eventos"])
        self.assertNotIn("bronze", d["unidades"])
        self.assertIsNone(oportunidade([gerente(1100), gerente(1900, quebra=True)]))

    def test_reabrir_auto_ligado_e_quadro_duvidoso_nao_criam_ativacao(self):
        for interrupcao in (cena(1300), gerente(1300, auto_geral=None),
                            dict(n=1301, t=1300, notas={})):
            d = observar_defesa(self.inicio + [gerente(1100), gerente(1200, auto_geral=False),
                                               interrupcao, gerente(1400), gerente(1500)])
            self.assertEqual([(a, b["t"]) for a, b in d["lotes"]], [(None, 1100)])
        d = observar_defesa(self.inicio + [gerente(1100, auto_geral=False), gerente(2700)])
        self.assertIsNone(d["lotes"][0][0])
        self.assertIsNotNone(d["bloqueio"])

    def test_alternancia_de_reforcos_prioridade_e_auto_no_rascunho(self):
        fotos = self.inicio + [
            gerente(1200, auto_geral=False), gerente(1400), gerente(1500),
            cena(1800, unidade="bronze"), cena(1900, unidade="soul"),
            gerente(2100, auto_geral=False), gerente(2300),
            cena(2400, unidade="witch"), cena(2600, unidade="trans"),
            cena(2800, "alvo", unidade="trans"), cena(2900),
            gerente(3000, auto_geral=False), gerente(3200),
            cena(3300, unidade="grim"), cena(3400, unidade="clover"),
            gerente(3500, auto_geral=False), gerente(3600), cena(3700, "resultado"),
            cena(3900, "resultado", "vitoria")]
        d = observar_defesa(fotos)
        sessao = dict(relogio=dict(originais=True, fim=4000), lacunas=0,
                      acoes=[dict(t=2700, duracao=50, pausa=0, tecla="T")])
        ritmos = [dict(estado="pendente", resumo="Faltam imagens.", antecedencia=None)]
        r = descrever(4, sessao, fotos, {}, ritmos, d)
        self.assertEqual(r["metas"]["ativacoesGerais"], 4)
        etapas = r["etapas"]
        ids = [e["id"] for e in etapas]
        self.assertEqual(ids[3:], ["geral", "espera", "dupla", "geral-2", "reforcos",
                                   "alvos", "geral-3", "reforcos-2", "geral-4", "fim"])
        self.assertEqual([e["seguinte"] for e in etapas], ids[1:] + [None])
        self.assertTrue(all(e["vinculo"] == "isolado" for e in etapas[1:]))
        blocos = {e["id"]: [p["t"] for p in e["evidencias"]] for e in etapas}
        self.assertEqual(blocos["reforcos"], [2400, 2600])
        self.assertEqual(blocos["reforcos-2"], [3300, 3400])
        self.assertEqual(blocos["geral-3"], [3000, 3200])
        self.assertEqual(blocos["alvos"], [2800])

    def test_sem_cortes_depois_da_sexta_ativacao_ou_oitava_prioridade(self):
        fotos = self.inicio + [self.bronze]
        for t in range(2100, 5700, 400):
            fotos.extend([gerente(t, auto_geral=False), gerente(t+100),
                          cena(t+200, "alvo", unidade="witch"), cena(t+300)])
        d = observar_defesa(fotos)
        prioridade, _ = _fim(d["eventos"], d["alvos"], [], [], False, None)
        etapas = list(_intercalar([*_defesa(d, None, []), prioridade]))
        self.assertEqual(sum(e.get("ativacao", False) for e in etapas), 9)
        self.assertEqual(len({e["id"] for e in etapas}), len(etapas))
        alvos = [e for e in etapas if e["id"].startswith("alvos")]
        self.assertEqual(len(alvos), 9)
        self.assertTrue(all(e["estado"] == "pendente" for e in alvos))
        self.assertTrue(all(e["evidencias"][0]["aposT"] is None for e in alvos))

    def test_prioridade_sem_tecla_nao_herda_confirmacao_de_outro_bloco(self):
        fotos = self.inicio + [self.bronze, gerente(2400, auto_geral=False), gerente(2600)]
        d = observar_defesa(fotos)
        auto = next(e for e in _defesa(d, None, []) if e["id"] == "geral")
        alvos = [cena(t, "alvo", unidade="witch") for t in (2200, 2700, 3000, 3300, 3600, 3900, 4200)]
        for sem_tecla in (0, 6):
            pares = [q["n"] for i, q in enumerate(alvos) if i != sem_tecla]
            prioridade, _ = _fim({}, alvos, [{}] * 6, pares, True, None)
            blocos = list(_intercalar([auto, prioridade]))
            self.assertEqual([e["id"] for e in blocos], ["alvos", "geral", "alvos-2"])
            if sem_tecla == 0:
                self.assertEqual(_trilha(blocos), "Prioridade de ataque")
                self.assertEqual(blocos[-1]["vinculo"], "isolado")
            else:
                self.assertEqual(blocos[0]["estado"], "observado")
                self.assertEqual(blocos[-1]["estado"], "observado")

    def test_a_trilha_para_mesmo_com_evidencia_posterior(self):
        etapas = [dict(id=i, titulo=i, estado=e) for i, e in
                  [("voto", "observado"), ("espera", "estimado"), ("fim", "observado")]]
        self.assertEqual(_trilha(etapas), "espera")
        self.assertEqual([e["vinculo"] for e in etapas], ["acompanhado", "pausa", "isolado"])
        self.assertIsNone(etapas[-1]["seguinte"])
